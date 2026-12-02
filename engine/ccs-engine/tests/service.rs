//! Service + folder store on a (temporary) project share.

use ccs_engine::process::Definitions;
use ccs_engine::store::{safe_segment, FolderStore};
use ccs_engine::Service;
use serde_json::{json, Value};
use std::path::Path;

fn service(root: &Path) -> Service {
    let defs = Definitions::builtin();
    let store = FolderStore::new(root, defs.layout.clone()).unwrap();
    Service::with(defs, store)
}

fn ok(svc: &Service, method: &str, args: Value) -> Value {
    svc.call(method, args).unwrap_or_else(|e| panic!("{method}: {}", e.message))
}

fn go(svc: &Service, id: &str, node: &str, extra: Value) -> Value {
    let mut action = json!({ "node": node });
    for (k, v) in extra.as_object().unwrap() {
        action[k] = v.clone();
    }
    ok(svc, "completeStep", json!([id, action]))
}

#[test]
fn create_phase_builds_the_folder_tree_on_the_share() {
    let dir = tempfile::tempdir().unwrap();
    let svc = service(dir.path());
    let out = ok(&svc, "createRun", json!([{ "location": "Site A", "prj": "PRJ-2041", "es": "ES-01" }]));
    let phase = dir.path().join("PRJ-2041/ES-01");
    assert!(phase.join("_ccs/lifecycle.json").is_file());
    assert!(phase.join("03_Production/DXF/Nested").is_dir());
    assert_eq!(out["run"]["folder"], "PRJ-2041/ES-01");
    assert_eq!(out["run"]["rev"], 1);

    let err = svc.call("createRun", json!([{ "location": "Site A", "prj": "PRJ-2041", "es": "ES-01" }])).unwrap_err();
    assert_eq!(err.kind, "conflict");

    // no PRJ-#: falls back to _NO-PRJ/<location>
    ok(&svc, "createRun", json!([{ "location": "Kho B", "es": "ES-02" }]));
    assert!(dir.path().join("_NO-PRJ/Kho B/ES-02/_ccs/lifecycle.json").is_file());
}

#[test]
fn state_is_read_from_disk_each_time_so_two_clients_see_each_other() {
    let dir = tempfile::tempdir().unwrap();
    let a = service(dir.path());
    let b = service(dir.path()); // e.g. the web server and a WPF app on the same share
    let id = ok(&a, "createRun", json!([{ "location": "L", "prj": "P1", "es": "E1" }]))["run"]["id"].as_str().unwrap().to_string();
    assert_eq!(ok(&b, "listRuns", json!([])).as_array().unwrap().len(), 1);
    go(&b, &id, "a1", json!({ "data": { "scope": "s" } }));
    let pending = &ok(&a, "getRun", json!([id]))["pending"];
    assert_eq!(pending[0]["node"]["id"], "a2");
}

#[test]
fn stale_rev_is_rejected() {
    let dir = tempfile::tempdir().unwrap();
    let svc = service(dir.path());
    let id = ok(&svc, "createRun", json!([{ "location": "L", "prj": "P1", "es": "E1" }]))["run"]["id"].as_str().unwrap().to_string();
    go(&svc, &id, "a1", json!({ "rev": 1, "data": { "scope": "s" } }));
    let err = svc.call("completeStep", json!([id, { "node": "a2", "rev": 1, "data": { "es": "E1" } }])).unwrap_err();
    assert_eq!(err.kind, "conflict");
    go(&svc, &id, "a2", json!({ "rev": 2, "data": { "es": "E1" } }));
}

#[test]
fn busy_lock_times_out_and_stale_lock_is_cleared() {
    let dir = tempfile::tempdir().unwrap();
    let mut svc = service(dir.path());
    let id = ok(&svc, "createRun", json!([{ "location": "L", "prj": "P1", "es": "E1" }]))["run"]["id"].as_str().unwrap().to_string();
    std::fs::write(dir.path().join("P1/_ccs/.lock"), "held").unwrap();
    svc.store.lock_timeout = std::time::Duration::from_millis(300);
    let err = svc.call("completeStep", json!([id, { "node": "a1", "data": { "scope": "s" } }])).unwrap_err();
    assert_eq!(err.kind, "busy");
    svc.store.stale_lock = std::time::Duration::from_millis(0);
    std::thread::sleep(std::time::Duration::from_millis(20));
    go(&svc, &id, "a1", json!({ "data": { "scope": "s" } }));
}

#[test]
fn release_writes_project_registry_and_blocks_reuse_in_next_phase() {
    let dir = tempfile::tempdir().unwrap();
    let svc = service(dir.path());
    let to_release = |es: &str| -> String {
        let id = ok(&svc, "createRun", json!([{ "location": "L", "prj": "PRJ-1", "es": es }]))["run"]["id"].as_str().unwrap().to_string();
        let steps: Vec<(&str, Value)> = vec![
            ("a1", json!({"data": {"scope": "s"}})), ("a2", json!({"data": {"prj": "PRJ-1", "es": es}})), ("a3", json!({})), ("d1", json!({"choice": "Yes"})),
            ("b1", json!({})), ("d2", json!({"choice": "Yes"})), ("b2", json!({"data": {"quantity": 2}})), ("b4", json!({"data": {"cover": true}})), ("b5", json!({})),
            ("d3", json!({"choice": "No"})), ("b9", json!({"data": {"gp": 12}})), ("b10", json!({"data": {"sap": true}})), ("b11", json!({"data": {"buyout": true}})),
            ("b12", json!({"data": {"quoting": "Q"}})), ("b13", json!({"data": {"reviewWaiver": "test"}})), ("b14", json!({})),
            ("c1", json!({"data": {"approval": "ok"}})), ("d5", json!({"choice": "No"})), ("c3", json!({})), ("d6", json!({"choice": "No"})),
            ("c5", json!({"data": {"welds": 1}})), ("c6", json!({"data": {"wps": "W1"}})), ("d7", json!({"choice": "Yes"})), ("c8", json!({"data": {"recorded": true}})), ("c9", json!({})),
            ("o1", json!({"data": {"ref": "x"}})), ("o2", json!({"data": {"single": true, "nested": true}})), ("o3", json!({"data": {"ref": "y"}})), ("o4", json!({"data": {"links": true}})),
            ("e1", json!({"data": {"release": es, "reviewWaiver": "test"}})),
        ];
        for (n, x) in steps {
            go(&svc, &id, n, x);
        }
        id
    };
    let id1 = to_release("ES-1");
    go(&svc, &id1, "e2", json!({ "data": { "assemblies": "B1", "parts": "p1" } }));
    let done = go(&svc, &id1, "e3", json!({}));
    assert_eq!(done["run"]["status"], "completed");
    assert!(dir.path().join("PRJ-1/_ccs/id-registry.json").is_file());
    assert_eq!(ok(&svc, "getRegistry", json!(["PRJ-1"])).as_array().unwrap().len(), 2);

    let id2 = to_release("ES-2");
    let err = svc.call("completeStep", json!([id2, { "node": "e2", "data": { "assemblies": "B2", "parts": "p1" } }])).unwrap_err();
    assert!(err.message.contains("p1"), "{}", err.message);
}

#[test]
fn evidence_counts_files_in_the_step_folder() {
    let dir = tempfile::tempdir().unwrap();
    let svc = service(dir.path());
    let run = ok(&svc, "createRun", json!([{ "location": "L", "prj": "P1", "es": "E1" }]))["run"].clone();
    let dxf = dir.path().join("P1/E1/03_Production/DXF");
    std::fs::write(dxf.join("Single/a.DXF"), "").unwrap();
    std::fs::write(dxf.join("Nested/n1.dxf"), "").unwrap();
    std::fs::write(dxf.join("Nested/readme.txt"), "").unwrap();
    let r: ccs_engine::run::Run = serde_json::from_value(run).unwrap();
    let ev = svc.store.evidence(&r, "detailed:o2").unwrap();
    assert_eq!(ev["count"], 2);
}

#[test]
fn diagrams_and_unknown_methods() {
    let dir = tempfile::tempdir().unwrap();
    let svc = service(dir.path());
    let id = ok(&svc, "createRun", json!([{ "location": "L", "prj": "P1", "es": "E1" }]))["run"]["id"].as_str().unwrap().to_string();
    let m = ok(&svc, "runDiagram", json!([id, "main"]));
    assert!(m.as_str().unwrap().contains("style n_a1 stroke:#D32F2F,stroke-width:4px"));
    assert!(m.as_str().unwrap().contains("style n_S stroke:#2E7D32"));
    assert!(ok(&svc, "processDiagram", json!(["SP-05"])).as_str().unwrap().starts_with("flowchart TD"));
    assert_eq!(svc.call("dropTables", json!([])).unwrap_err().kind, "not_found");
    let env = svc.call_envelope("getRun", json!(["nope"]));
    assert_eq!(env["ok"], false);
}

#[test]
fn folder_names_are_safe_on_windows_shares() {
    assert_eq!(safe_segment("PRJ:12/3").unwrap(), "PRJ_12_3");
    assert_eq!(safe_segment(" Site A. ").unwrap(), "Site A");
    assert!(safe_segment("..").is_err());
    assert!(safe_segment("CON").is_err());
    assert!(safe_segment("").is_err());
}
