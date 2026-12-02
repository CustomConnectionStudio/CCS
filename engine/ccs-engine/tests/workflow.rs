//! Acceptance tests for the flow rules (spec: devNotes.md, US-2..US-6).

use ccs_engine::process::Definitions;
use ccs_engine::run::{Run, RunStatus, TrackStatus};
use ccs_engine::workflow::{complete, create_run, pending_steps, Action, Effect, IdRecord, NewRun};
use serde_json::{json, Map, Value};

fn defs() -> Definitions {
    Definitions::builtin()
}

fn new_run(d: &Definitions) -> Run {
    create_run(d, "r1".into(), NewRun { location: "Site A".into(), prj: "PRJ-100".into(), es: "ES-1".into(), scope: "Platform".into() }, "t0").unwrap()
}

fn ready(d: &Definitions, r: &Run) -> Vec<String> {
    let mut v: Vec<String> = pending_steps(d, r).unwrap().into_iter().filter(|p| p.ready).map(|p| format!("{}:{}", p.track, p.node.id)).collect();
    v.sort();
    v
}

fn data(v: Value) -> Map<String, Value> {
    v.as_object().cloned().unwrap_or_default()
}

struct T<'a> {
    d: &'a Definitions,
    run: Run,
    registry: Vec<IdRecord>,
}

impl<'a> T<'a> {
    fn new(d: &'a Definitions) -> Self {
        Self { d, run: new_run(d), registry: vec![] }
    }
    fn try_on(&self, track: &str, node: &str, choice: Option<&str>, v: Value) -> Result<(Run, Vec<Effect>), String> {
        let a = Action { track: track.into(), node: node.into(), choice: choice.map(str::to_string), data: data(v), ..Default::default() };
        complete(self.d, &self.run, &a, &self.registry, "t").map_err(|e| e.message)
    }
    fn step(&mut self, node: &str, v: Value) -> Vec<Effect> {
        let (r, e) = self.try_on("main", node, None, v).unwrap_or_else(|e| panic!("{node}: {e}"));
        self.run = r;
        e
    }
    fn choose(&mut self, node: &str, c: &str) {
        let (r, _) = self.try_on("main", node, Some(c), json!({})).unwrap_or_else(|e| panic!("{node}: {e}"));
        self.run = r;
    }
    fn side(&mut self, node: &str, c: Option<&str>, v: Value) {
        let (r, _) = self.try_on("SP-01-1", node, c, v).unwrap_or_else(|e| panic!("side {node}: {e}"));
        self.run = r;
    }
    fn err(&self, node: &str, c: Option<&str>, v: Value) -> String {
        self.try_on("main", node, c, v).expect_err(&format!("{node} should fail"))
    }
    /// Ready steps of people (AI review tracks left out; they have their own test).
    fn ready(&self) -> Vec<String> {
        ready(self.d, &self.run).into_iter().filter(|x| !x.starts_with("AI-")).collect()
    }
    fn on(&mut self, track: &str, node: &str, choice: Option<&str>, user: &str, v: Value) -> Result<Vec<Effect>, String> {
        let a = Action { track: track.into(), node: node.into(), choice: choice.map(str::to_string), data: data(v), user: Some(user.into()), ..Default::default() };
        let (r, e) = complete(self.d, &self.run, &a, &self.registry, "t").map_err(|e| e.message)?;
        self.run = r;
        Ok(e)
    }

    fn intake(&mut self) {
        self.step("a1", json!({"scope": "Platform"}));
        self.step("a2", json!({"prj": "PRJ-100", "es": "ES-1"}));
        self.step("a3", json!({}));
        self.choose("d1", "Yes");
    }
    fn estimating_with_qty(&mut self) {
        self.step("b1", json!({}));
        self.choose("d2", "Yes");
        self.step("b2", json!({"quantity": 4}));
        self.step("b4", json!({"cover": true}));
        self.step("b5", json!({}));
        self.choose("d3", "No");
        self.step("b9", json!({"gp": 18}));
        self.step("b10", json!({"sap": true}));
        self.step("b11", json!({"buyout": true}));
        self.step("b12", json!({"quoting": "Q-1"}));
        self.step("b13", json!({"reviewWaiver": "reviewed by hand (test)"}));
        self.step("b14", json!({}));
    }
    fn production(&mut self) {
        self.step("c1", json!({"approval": "PM mail"}));
        self.choose("d5", "No");
        self.step("c3", json!({}));
        self.choose("d6", "No");
        self.step("c5", json!({"welds": 12}));
        self.step("c6", json!({"wps": "WPS-01\nWPS-02"}));
        self.choose("d7", "Yes");
        self.step("c8", json!({"recorded": true}));
        self.step("c9", json!({}));
    }
    fn outputs(&mut self) {
        self.step("o1", json!({"ref": "folder"}));
        self.step("o2", json!({"single": true, "nested": true}));
        self.step("o3", json!({"ref": "nc1"}));
        self.step("o4", json!({"links": true}));
        self.step("e1", json!({"release": "ES-1", "reviewWaiver": "reviewed by hand (test)"}));
    }
}

#[test]
fn start_node_is_passed_automatically() {
    let d = defs();
    assert_eq!(ready(&d, &new_run(&d)), ["main:a1"]);
}

#[test]
fn missing_info_loops_back_through_rfi() {
    let d = defs();
    let mut t = T::new(&d);
    t.step("a1", json!({"scope": "x"}));
    t.step("a2", json!({"es": "ES-1"}));
    t.step("a3", json!({}));
    t.choose("d1", "No");
    assert_eq!(t.ready(), ["main:a4"]);
    assert!(t.err("a4", None, json!({})).contains("required"));
    t.step("a4", json!({"rfi": "RFI-7"}));
    assert_eq!(t.ready(), ["main:a3"]);
}

#[test]
fn happy_path_through_release_registers_ids() {
    let d = defs();
    let mut t = T::new(&d);
    t.intake();
    t.step("b1", json!({}));
    t.choose("d2", "Yes");
    t.step("b2", json!({"quantity": 4}));
    t.step("b4", json!({"cover": true}));
    t.step("b5", json!({}));
    t.choose("d3", "No");
    assert!(t.err("b9", None, json!({})).contains("GP"));
    t.step("b9", json!({"gp": 18}));
    t.step("b10", json!({"sap": true}));
    t.step("b11", json!({"buyout": true}));
    let fx = t.step("b12", json!({"quoting": "Q-1"}));
    assert!(fx.iter().any(|e| matches!(e, Effect::Handoff { to, .. } if to == "sa")));
    assert_eq!(t.run.handoffs.len(), 1);
    t.step("b13", json!({"reviewWaiver": "reviewed by hand (test)"}));
    t.step("b14", json!({}));
    t.production();

    // parallel outputs: release waits until all four are done
    assert_eq!(t.ready(), ["main:o1", "main:o2", "main:o3", "main:o4"]);
    t.step("o1", json!({"ref": "folder"}));
    t.step("o2", json!({"single": true, "nested": true}));
    t.step("o3", json!({"ref": "nc1"}));
    assert!(!t.ready().contains(&"main:e1".to_string()));
    assert!(t.err("e1", None, json!({"release": "ES-1"})).contains("waiting"));
    t.step("o4", json!({"links": true}));
    assert_eq!(t.ready().iter().filter(|x| x.starts_with("main:")).collect::<Vec<_>>(), ["main:e1"]);

    t.step("e1", json!({"release": "ES-1", "reviewWaiver": "reviewed by hand (test)"}));
    t.step("e2", json!({"assemblies": "B1\nB2", "parts": "p1\np2"}));
    let fx = t.step("e3", json!({}));
    assert_eq!(t.run.status, RunStatus::Completed);
    assert!(fx.contains(&Effect::RegisterIds { key: "PRJ-100".into(), assemblies: vec!["B1".into(), "B2".into()], parts: vec!["p1".into(), "p2".into()] }));
    assert!(fx.contains(&Effect::Completed));
}

#[test]
fn quantity_tbd_starts_oem_side_track_and_revision_waits_for_it() {
    let d = defs();
    let mut t = T::new(&d);
    t.intake();
    t.step("b1", json!({}));
    t.choose("d2", "No");
    let fx = t.step("b3", json!({}));
    assert_eq!(t.run.fields.quantity, Some(1.0));
    assert!(t.run.fields.quantity_tbd);
    assert!(fx.contains(&Effect::SideTrackStarted { track: "SP-01-1".into(), diagram: "SP-01".into() }));
    assert_eq!(t.ready(), ["SP-01-1:a3", "main:b4"]);

    t.step("b4", json!({"cover": true}));
    t.step("b5", json!({}));
    t.choose("d3", "Yes");
    t.step("b6", json!({"revision": "Rev 0A"}));
    assert!(t.err("d4", Some("Yes"), json!({})).contains("TBD"));
    t.choose("d4", "No");
    assert!(t.err("b8", None, json!({})).contains("not received"));

    t.side("a3", None, json!({}));
    t.side("d2", Some("No"), json!({}));
    t.side("a5", None, json!({"tally": "T-9"}));
    t.side("a4", None, json!({}));
    t.side("a6", None, json!({"quantity": 6}));
    assert_eq!(t.run.track("SP-01-1").unwrap().status, TrackStatus::Done);
    assert!(!t.run.fields.quantity_tbd);

    t.step("b8", json!({}));
    t.choose("d4", "Yes");
    t.step("b7", json!({"quantity": 6}));
    assert_eq!(t.ready(), ["main:b9"], "goes on to quoting, not back to review");
}

#[test]
fn missing_wps_loops_back_to_matching() {
    let d = defs();
    let mut t = T::new(&d);
    t.intake();
    t.estimating_with_qty();
    t.step("c1", json!({"approval": "x"}));
    t.choose("d5", "Yes");
    t.step("c2", json!({}));
    t.step("c5", json!({"welds": 3}));
    t.step("c6", json!({}));
    assert!(t.err("d7", Some("Yes"), json!({})).contains("empty"));
    t.choose("d7", "No");
    t.step("c7", json!({"email": "QA team"}));
    assert_eq!(t.ready(), ["main:c6"]);
}

#[test]
fn release_rejects_ids_already_used_in_the_same_project() {
    let d = defs();
    let mut t = T::new(&d);
    t.intake();
    t.estimating_with_qty();
    t.production();
    t.outputs();
    t.registry = vec![
        IdRecord { key: "PRJ-100".into(), kind: "assembly".into(), id: "B1".into(), run_id: String::new(), es: String::new(), at: String::new() },
        IdRecord { key: "PRJ-999".into(), kind: "assembly".into(), id: "B2".into(), run_id: String::new(), es: String::new(), at: String::new() },
    ];
    assert!(t.err("e2", None, json!({"assemblies": "B1\nB2"})).contains("B1"));
    assert!(t.err("e2", None, json!({"assemblies": "B3\nB3"})).contains("B3"));
    t.step("e2", json!({"assemblies": "B2\nB3"})); // B2 belongs to another project: fine
    assert_eq!(t.ready(), ["main:e3"]);
}

#[test]
fn validation_of_field_types() {
    let d = defs();
    let mut t = T::new(&d);
    t.intake();
    t.step("b1", json!({}));
    t.choose("d2", "Yes");
    assert!(t.err("b2", None, json!({"quantity": "abc"})).contains("not valid"));
    assert!(t.err("b2", None, json!({"quantity": 0})).contains("not valid"));
    t.step("b2", json!({"quantity": "3"}));
    assert_eq!(t.run.fields.quantity, Some(3.0));
    assert!(t.err("b4", None, json!({"cover": false})).contains("required"));
    t.step("b4", json!({"cover": "on"}));
    t.step("b5", json!({}));
    assert!(t.err("d3", Some("Maybe"), json!({})).contains("Yes or No"));
    assert!(t.err("b9", None, json!({})).contains("not currently active"));
}

#[test]
fn ai_review_runs_as_a_parallel_track_and_gates_sending() {
    let d = defs();
    let mut t = T::new(&d);
    t.intake();
    t.step("b1", json!({}));
    t.choose("d2", "Yes");
    t.step("b2", json!({"quantity": 4}));
    let fx = t.step("b4", json!({"cover": true}));
    assert!(fx.contains(&Effect::ReviewStarted { track: "AI-prelim-sd-1".into(), review: "prelim-sd".into() }));
    let ai = t.run.track("AI-prelim-sd-1").unwrap();
    assert_eq!(ai.active, ["a1"], "start node passed, AI collects inputs");
    assert_eq!(ai.context.as_ref().unwrap()["dirs"][0], "02_Estimating/Shop Drawing Rev0 IFA");

    // the main flow does not wait for the review
    assert_eq!(t.ready(), ["main:b5"]);
    let p = pending_steps(&d, &t.run).unwrap();
    assert_eq!(p.iter().find(|x| x.track == "AI-prelim-sd-1").unwrap().actor, "ai");

    // only the AI does AI steps, and the AI never does a person's step
    assert!(t.on("AI-prelim-sd-1", "a1", None, "anna", json!({})).unwrap_err().contains("AI review"));
    assert!(t.on("main", "b5", None, "ai:copilot", json!({})).unwrap_err().contains("only complete its own"));

    t.on("AI-prelim-sd-1", "a1", None, "ai:copilot", json!({})).unwrap();
    t.on("AI-prelim-sd-1", "a2", None, "ai:copilot", json!({"findings": 2, "summary": "qty on sheet 3 differs"})).unwrap();
    t.on("AI-prelim-sd-1", "d1", Some("Yes"), "anna", json!({})).unwrap();
    t.on("AI-prelim-sd-1", "a3", None, "anna", json!({"accepted": 1, "rejected": 1})).unwrap();
    t.on("AI-prelim-sd-1", "a4", None, "anna", json!({})).unwrap();
    t.on("AI-prelim-sd-1", "d2", Some("Yes"), "anna", json!({})).unwrap();
    t.on("AI-prelim-sd-1", "a5", None, "anna", json!({"fix": "sheet 3 qty corrected"})).unwrap();
    assert_eq!(t.run.track("AI-prelim-sd-1").unwrap().active, ["a2"], "fixed output is reviewed again");

    // meanwhile the main flow reaches quoting, which starts a second review
    t.step("b5", json!({}));
    t.choose("d3", "No");
    t.step("b9", json!({"gp": 18}));
    t.step("b10", json!({"sap": true}));
    t.step("b11", json!({"buyout": true}));
    t.step("b12", json!({"quoting": "Q-1"}));
    assert!(t.run.track("AI-quoting-2").is_some());

    // gate: 2.e send package waits for both reviews (or a waiver)
    let e = t.err("b13", None, json!({}));
    assert!(e.contains("Prelim Shop Drawing") && e.contains("Quoting package"), "{e}");

    t.on("AI-prelim-sd-1", "a2", None, "ai:copilot", json!({"findings": 0})).unwrap();
    t.on("AI-prelim-sd-1", "d1", Some("No"), "anna", json!({})).unwrap();
    assert_eq!(t.run.track("AI-prelim-sd-1").unwrap().status, TrackStatus::Done);
    let e = t.err("b13", None, json!({}));
    assert!(!e.contains("Prelim") && e.contains("Quoting"), "{e}");

    // waiver for the quoting review is recorded in the history
    t.step("b13", json!({"reviewWaiver": "Copilot quota used up; PM checked the quote"}));
    let h = t.run.history.iter().rev().find(|h| h.node == "b13").unwrap();
    assert_eq!(h.data.as_ref().unwrap()["waivedReviews"], json!(["quoting"]));
}
