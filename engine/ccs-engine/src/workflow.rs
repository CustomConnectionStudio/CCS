//! Pure workflow functions: (definitions, run, action) -> new run + effects.
//!
//! Flow rules derived from the process JSON:
//!  * flow edge     = solid edge, or any edge with loop_back (wait/rework loops)
//!  * hand-off edge = dashed edge without loop_back (another team or a side flow)
//!  * dec node      = the user picks one outgoing edge by its condition (Yes/No)
//!  * other node    = completing it activates every outgoing flow edge (parallel split)
//!  * join          = an active node waits while another active token can still reach it
//!  * term node     = passed automatically; a term node without outgoing flow ends the track

use crate::error::{EngineError, Result};
use crate::process::{Definitions, Diagram, FieldDef, REVIEW_DIAGRAM};
use crate::rules;
use crate::run::*;
use serde::{Deserialize, Serialize};
use serde_json::{Map, Value};
use std::collections::HashSet;

pub fn now() -> String {
    chrono::Utc::now().to_rfc3339_opts(chrono::SecondsFormat::Millis, true)
}

#[derive(Debug, Clone, Default, Deserialize)]
pub struct NewRun {
    pub location: String,
    #[serde(default)]
    pub prj: String,
    pub es: String,
    #[serde(default)]
    pub scope: String,
}

#[derive(Debug, Clone, Default, Deserialize)]
pub struct Action {
    #[serde(default = "main_track")]
    pub track: String,
    pub node: String,
    #[serde(default)]
    pub choice: Option<String>,
    #[serde(default)]
    pub data: Map<String, Value>,
    #[serde(default)]
    pub user: Option<String>,
    /// The `rev` the client saw; a mismatch means someone else saved first.
    #[serde(default)]
    pub rev: Option<u64>,
}

fn main_track() -> String {
    "main".into()
}

#[derive(Debug, Clone, PartialEq, Serialize)]
#[serde(tag = "type", rename_all = "camelCase")]
pub enum Effect {
    #[serde(rename_all = "camelCase")]
    RegisterIds { key: String, assemblies: Vec<String>, parts: Vec<String> },
    Handoff { to: String, label: String },
    SideTrackStarted { track: String, diagram: String },
    ReviewStarted { track: String, review: String },
    Completed,
}

/// Registry row: one released assembly or part ID.
#[derive(Debug, Clone, Deserialize, Serialize, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct IdRecord {
    pub key: String,
    pub kind: String,
    pub id: String,
    #[serde(default)]
    pub run_id: String,
    #[serde(default)]
    pub es: String,
    #[serde(default)]
    pub at: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct Pending {
    pub track: String,
    pub diagram: String,
    pub node: crate::process::Node,
    pub ready: bool,
    /// "ai" for steps only the AI review worker may complete, else "person".
    pub actor: &'static str,
    pub choices: Option<Vec<String>>,
    pub fields: Vec<FieldDef>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub evidence: Option<Value>,
    /// Gate steps: AI reviews still open (labels). Completing needs them done or a waiver.
    #[serde(rename = "reviewsOpen", skip_serializing_if = "Vec::is_empty")]
    pub reviews_open: Vec<String>,
}

/// Can `from` reach `to` along flow edges without passing through `to` first?
fn reaches(dg: &Diagram, from: &str, to: &str) -> bool {
    let mut seen: HashSet<&str> = HashSet::from([from]);
    let mut stack = vec![from];
    while let Some(cur) = stack.pop() {
        for e in dg.flow_out(cur) {
            if e.to == to {
                return true;
            }
            if seen.insert(&e.to) {
                stack.push(&e.to);
            }
        }
    }
    false
}

pub fn is_ready(dg: &Diagram, track: &Track, node: &str) -> bool {
    track.active.iter().any(|a| a == node) && !track.active.iter().any(|y| y != node && reaches(dg, y, node))
}

pub fn create_run(defs: &Definitions, id: String, input: NewRun, at: &str) -> Result<Run> {
    let es = input.es.trim().to_string();
    let location = input.location.trim().to_string();
    if es.is_empty() {
        return Err(EngineError::validation("Phase code ES-# is required."));
    }
    if location.is_empty() {
        return Err(EngineError::validation("Project location is required."));
    }
    let dg = defs.process.diagram("detailed")?;
    let start = dg
        .nodes
        .iter()
        .find(|n| n.kind == "term" && !dg.edges.iter().any(|e| e.to == n.id && e.is_flow()))
        .ok_or_else(|| EngineError::validation("Process has no start node."))?;
    let mut run = Run {
        schema: 1,
        id,
        location,
        prj: input.prj.trim().to_string(),
        es,
        scope: input.scope.trim().to_string(),
        created_at: at.into(),
        updated_at: at.into(),
        status: RunStatus::Active,
        fields: Fields::default(),
        tracks: vec![Track {
            id: "main".into(),
            diagram: "detailed".into(),
            active: vec![start.id.clone()],
            status: TrackStatus::Active,
            started_at: Some(at.into()),
            ended_at: None,
            context: None,
        }],
        history: vec![],
        handoffs: vec![],
        rev: 0,
        folder: None,
    };
    auto_advance(dg, &mut run, 0, at);
    Ok(run)
}

/// Everything a user could act on now, across the main track and side tracks.
pub fn pending_steps(defs: &Definitions, run: &Run) -> Result<Vec<Pending>> {
    let mut out = vec![];
    for t in run.tracks.iter().filter(|t| t.status == TrackStatus::Active) {
        let dg = defs.process.diagram(&t.diagram)?;
        for id in &t.active {
            let node = dg.node(id).ok_or_else(|| EngineError::validation(format!("Unknown node {id}")))?;
            out.push(Pending {
                track: t.id.clone(),
                diagram: t.diagram.clone(),
                node: node.clone(),
                ready: is_ready(dg, t, id),
                actor: actor_of(&node.kind),
                choices: (node.kind == "dec").then(|| dg.flow_out(id).filter_map(|e| e.condition.clone()).collect()),
                fields: defs.forms.fields(&t.diagram, id).to_vec(),
                evidence: None,
                reviews_open: open_reviews(defs, run, &format!("{}:{id}", t.diagram)).into_iter().map(|(_, l)| l).collect(),
            });
        }
    }
    Ok(out)
}

/// Validate and normalise submitted form data against the step's field definitions.
pub fn normalise(fields: &[FieldDef], data: &Map<String, Value>) -> Result<Map<String, Value>> {
    let mut out = Map::new();
    for fd in fields {
        let raw = data.get(&fd.name).cloned().unwrap_or(Value::Null);
        let v = match fd.kind.as_str() {
            "number" => {
                let n = match &raw {
                    Value::Number(n) => n.as_f64(),
                    Value::String(s) if s.trim().is_empty() => None,
                    Value::String(s) => Some(s.trim().parse::<f64>().map_err(|_| invalid(fd))?),
                    Value::Null => None,
                    _ => return Err(invalid(fd)),
                };
                if let Some(x) = n {
                    if !x.is_finite() || fd.min.is_some_and(|m| x < m) {
                        return Err(invalid(fd));
                    }
                }
                n.map(Value::from).unwrap_or(Value::Null)
            }
            "check" => Value::Bool(matches!(&raw, Value::Bool(true)) || matches!(raw.as_str(), Some("true" | "on"))),
            "list" => {
                let items: Vec<Value> = match &raw {
                    Value::Array(a) => a.iter().map(|v| v.as_str().map(str::to_string).unwrap_or_else(|| v.to_string())).collect(),
                    Value::String(s) => s.lines().map(str::to_string).collect(),
                    _ => vec![],
                }
                .into_iter()
                .map(|s: String| s.trim().to_string())
                .filter(|s| !s.is_empty())
                .map(Value::String)
                .collect();
                Value::Array(items)
            }
            _ => Value::String(match &raw {
                Value::String(s) => s.trim().to_string(),
                Value::Null => String::new(),
                other => other.to_string(),
            }),
        };
        let empty = match &v {
            Value::Null => true,
            Value::Bool(b) => !b,
            Value::String(s) => s.is_empty(),
            Value::Array(a) => a.is_empty(),
            _ => false,
        };
        if fd.required && empty {
            return Err(EngineError::validation(format!("\"{}\" is required.", fd.label)));
        }
        out.insert(fd.name.clone(), v);
    }
    Ok(out)
}

/// User names starting with this prefix are the AI review worker (e.g. "ai:copilot").
pub const AI_USER_PREFIX: &str = "ai:";

fn actor_of(kind: &str) -> &'static str {
    if kind == "ai" { "ai" } else { "person" }
}

/// AI steps only by the AI worker; every other step only by a person (FR-016).
fn check_actor(kind: &str, user: Option<&str>) -> Result<()> {
    let is_ai_user = user.is_some_and(|u| u.starts_with(AI_USER_PREFIX));
    match (kind == "ai", is_ai_user) {
        (true, false) => Err(EngineError::validation("This step is done by the AI review. A person cannot complete it.")),
        (false, true) => Err(EngineError::validation("The AI may only complete its own review steps.")),
        _ => Ok(()),
    }
}

/// Reviews a gate step waits for that are not finished yet (review id + label).
pub fn open_reviews(defs: &Definitions, run: &Run, step_key: &str) -> Vec<(String, String)> {
    let Some(ids) = defs.forms.review_gates.get(step_key) else { return vec![] };
    ids.iter()
        .filter_map(|id| {
            // the latest track for this review decides
            let t = run.tracks.iter().rev().find(|t| t.context.as_ref().and_then(|c| c["review"].as_str()) == Some(id))?;
            (t.status != TrackStatus::Done).then(|| (id.clone(), t.context.as_ref().and_then(|c| c["label"].as_str()).unwrap_or(id).to_string()))
        })
        .collect()
}

fn invalid(fd: &FieldDef) -> EngineError {
    EngineError::validation(format!("\"{}\" is not valid.", fd.label))
}

fn duplicates(list: &[String]) -> Vec<String> {
    let mut seen = HashSet::new();
    let mut dup = vec![];
    for x in list {
        if !seen.insert(x) && !dup.contains(x) {
            dup.push(x.clone());
        }
    }
    dup
}

/// Complete one step. `registry` holds the IDs already released in the project.
pub fn complete(defs: &Definitions, run_in: &Run, action: &Action, registry: &[IdRecord], at: &str) -> Result<(Run, Vec<Effect>)> {
    let mut run = run_in.clone();
    if run.status != RunStatus::Active {
        return Err(EngineError::validation("This phase is already finished."));
    }
    let ti = run
        .tracks
        .iter()
        .position(|t| t.id == action.track && t.status == TrackStatus::Active)
        .ok_or_else(|| EngineError::validation("Track is not active."))?;
    let diagram_id = run.tracks[ti].diagram.clone();
    let dg = defs.process.diagram(&diagram_id)?;
    let node = dg
        .node(&action.node)
        .filter(|n| run.tracks[ti].active.contains(&n.id))
        .ok_or_else(|| EngineError::validation("That step is not currently active."))?;
    if !is_ready(dg, &run.tracks[ti], &node.id) {
        return Err(EngineError::validation("This step is waiting for parallel branches to finish."));
    }
    let key = format!("{diagram_id}:{}", node.id);
    check_actor(&node.kind, action.user.as_deref())?;
    let mut data = normalise(defs.forms.fields(&diagram_id, &node.id), &action.data)?;

    // Gate: outputs must be AI-reviewed before they leave (or a person writes why not).
    let open = open_reviews(defs, &run, &key);
    if !open.is_empty() {
        let waiver = action.data.get("reviewWaiver").and_then(Value::as_str).map(str::trim).unwrap_or_default();
        if waiver.is_empty() {
            let names: Vec<&str> = open.iter().map(|(_, l)| l.as_str()).collect();
            return Err(EngineError::validation(format!(
                "AI review not finished: {}. Finish the review, or give a waiver reason (reviewWaiver).",
                names.join("; ")
            )));
        }
        data.insert("reviewWaiver".into(), Value::String(waiver.to_string()));
        data.insert("waivedReviews".into(), Value::Array(open.iter().map(|(id, _)| Value::String(id.clone())).collect()));
    }
    let mut effects = vec![];

    let next: Vec<String> = if node.kind == "dec" {
        let choice = action.choice.as_deref().unwrap_or_default();
        let edge = dg
            .flow_out(&node.id)
            .find(|e| e.condition.as_deref() == Some(choice))
            .ok_or_else(|| EngineError::validation("Choose Yes or No."))?;
        vec![edge.to.clone()]
    } else {
        dg.flow_out(&node.id).map(|e| e.to.clone()).collect()
    };

    rules::guard(&key, &run.fields, action.choice.as_deref())?;

    if key == rules::MARK_IDS_STEP {
        let id_key = run.id_key().to_string();
        let as_list = |k: &str| -> Vec<String> {
            data.get(k).and_then(Value::as_array).map(|a| a.iter().filter_map(|v| v.as_str().map(String::from)).collect()).unwrap_or_default()
        };
        let all: Vec<String> = as_list("assemblies").into_iter().chain(as_list("parts")).collect();
        let mut clash = duplicates(&all);
        for r in registry.iter().filter(|r| r.key == id_key && all.contains(&r.id)) {
            if !clash.contains(&r.id) {
                clash.push(r.id.clone());
            }
        }
        if !clash.is_empty() {
            return Err(EngineError::validation(format!("Duplicate IDs in {id_key}: {}", clash.join(", "))));
        }
    }

    rules::apply(&key, &mut run, &data);
    run.history.push(HistoryEntry {
        at: at.into(),
        track: action.track.clone(),
        diagram: diagram_id.clone(),
        node: node.id.clone(),
        choice: action.choice.clone().filter(|_| node.kind == "dec"),
        data: (!data.is_empty()).then_some(data.clone()),
        user: action.user.clone(),
        auto: false,
    });

    if key == rules::RECORD_IDS_STEP {
        effects.push(Effect::RegisterIds {
            key: run.id_key().to_string(),
            assemblies: run.fields.assemblies.clone(),
            parts: run.fields.parts.clone(),
        });
    }

    for e in dg.handoff_out(&node.id) {
        let target = dg.node(&e.to).ok_or_else(|| EngineError::validation(format!("Unknown node {}", e.to)))?;
        if let Some(side) = defs.forms.side_tracks.get(&format!("{diagram_id}:{}", target.id)) {
            let n = run.tracks.iter().filter(|t| t.diagram == side.diagram).count() + 1;
            let sid = format!("{}-{n}", side.diagram);
            run.tracks.push(Track {
                id: sid.clone(),
                diagram: side.diagram.clone(),
                active: vec![side.start.clone()],
                status: TrackStatus::Active,
                started_at: Some(at.into()),
                ended_at: None,
                context: None,
            });
            effects.push(Effect::SideTrackStarted { track: sid, diagram: side.diagram.clone() });
        } else {
            run.handoffs.push(Handoff { at: at.into(), from: node.id.clone(), to: target.id.clone(), label: target.label.clone(), reference: data.clone() });
            effects.push(Effect::Handoff { to: target.id.clone(), label: target.label.clone() });
        }
    }

    if let Some(trig) = defs.forms.review_triggers.get(&key) {
        let review_dg = defs.process.diagram(REVIEW_DIAGRAM)?;
        let start = review_dg
            .nodes
            .iter()
            .find(|n| n.kind == "term" && !review_dg.edges.iter().any(|e| e.to == n.id && e.is_flow()))
            .ok_or_else(|| EngineError::validation("Review diagram has no start node."))?;
        let n = run.tracks.iter().filter(|t| t.diagram == REVIEW_DIAGRAM).count() + 1;
        let tid = format!("AI-{}-{n}", trig.review);
        run.tracks.push(Track {
            id: tid.clone(),
            diagram: REVIEW_DIAGRAM.into(),
            active: vec![start.id.clone()],
            status: TrackStatus::Active,
            started_at: Some(at.into()),
            ended_at: None,
            context: Some(serde_json::json!({ "review": trig.review, "label": trig.label, "dirs": trig.dirs, "triggeredBy": key })),
        });
        let new_ti = run.tracks.len() - 1;
        auto_advance(review_dg, &mut run, new_ti, at);
        effects.push(Effect::ReviewStarted { track: tid, review: trig.review.clone() });
    }

    let t = &mut run.tracks[ti];
    t.active.retain(|a| a != &node.id);
    for n in next {
        if !t.active.contains(&n) {
            t.active.push(n);
        }
    }
    auto_advance(dg, &mut run, ti, at);

    let t = &mut run.tracks[ti];
    if t.active.is_empty() {
        t.status = TrackStatus::Done;
        t.ended_at = Some(at.into());
    }
    if t.id == "main" && t.status == TrackStatus::Done {
        run.status = RunStatus::Completed;
        for other in run.tracks.iter_mut().filter(|x| x.status == TrackStatus::Active) {
            other.status = TrackStatus::Cancelled;
        }
        effects.push(Effect::Completed);
    }
    run.updated_at = at.into();
    Ok((run, effects))
}

/// Pass through term nodes (start, "→ x" connectors, END) without user action.
fn auto_advance(dg: &Diagram, run: &mut Run, ti: usize, at: &str) {
    for _ in 0..100 {
        let track = &run.tracks[ti];
        let Some(id) = track
            .active
            .iter()
            .find(|x| dg.node(x).is_some_and(|n| n.kind == "term") && is_ready(dg, track, x))
            .cloned()
        else {
            return;
        };
        run.history.push(HistoryEntry {
            at: at.into(),
            track: track.id.clone(),
            diagram: track.diagram.clone(),
            node: id.clone(),
            choice: None,
            data: None,
            user: None,
            auto: true,
        });
        let next: Vec<String> = dg.flow_out(&id).map(|e| e.to.clone()).collect();
        let track = &mut run.tracks[ti];
        track.active.retain(|x| x != &id);
        for n in next {
            if !track.active.contains(&n) {
                track.active.push(n);
            }
        }
    }
}

/// Phase group (p1..p4) the main track is in, or "done".
pub fn current_phase(defs: &Definitions, run: &Run) -> Option<String> {
    if run.status == RunStatus::Completed {
        return Some("done".into());
    }
    let dg = defs.process.diagram("detailed").ok()?;
    let main = run.track("main")?;
    dg.node(main.active.first()?)?.group.clone()
}
