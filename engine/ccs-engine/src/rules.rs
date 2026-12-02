//! Step-specific behaviour that cannot be expressed as form fields:
//! guards (block a step or a branch until a condition holds) and
//! effects on the phase data when a step completes.
//! Keys are "<diagramId>:<nodeId>", the same keys as process/step_forms.json.

use crate::error::{EngineError, Result};
use crate::run::{Fields, Run};
use serde_json::{Map, Value};

fn num(d: &Map<String, Value>, k: &str) -> Option<f64> {
    d.get(k).and_then(Value::as_f64)
}
fn text(d: &Map<String, Value>, k: &str) -> String {
    d.get(k).and_then(Value::as_str).unwrap_or_default().to_string()
}
fn list(d: &Map<String, Value>, k: &str) -> Vec<String> {
    d.get(k)
        .and_then(Value::as_array)
        .map(|a| a.iter().filter_map(|v| v.as_str().map(str::to_string)).collect())
        .unwrap_or_default()
}

/// Checked before a step completes. `choice` is the decision branch ("Yes"/"No") if any.
pub fn guard(key: &str, f: &Fields, choice: Option<&str>) -> Result<()> {
    let fail = |m: &str| Err(EngineError::validation(m));
    match key {
        "detailed:d4" if choice == Some("Yes") && !f.quantity_ready() => {
            fail("Quantity is still TBD – wait for the OEM take-off.")
        }
        "detailed:b8" if !f.quantity_ready() => fail("Quantity from OEM not received yet."),
        "detailed:d7" if choice == Some("Yes") && f.wps.is_empty() => fail("The WPS list is empty."),
        _ => Ok(()),
    }
}

/// Applied after validation, when the step is recorded.
pub fn apply(key: &str, run: &mut Run, d: &Map<String, Value>) {
    let f = &mut run.fields;
    match key {
        "detailed:a2" => {
            run.prj = text(d, "prj");
            run.es = text(d, "es");
        }
        "detailed:b2" | "detailed:b7" | "SP-01:a6" => {
            f.quantity = num(d, "quantity");
            f.quantity_tbd = false;
        }
        "detailed:b3" => {
            f.quantity = Some(1.0);
            f.quantity_tbd = true;
        }
        "detailed:b9" => f.gp = num(d, "gp"),
        "detailed:b12" => f.quoting_package = Some(text(d, "quoting")),
        "detailed:c5" => f.weld_count = num(d, "welds"),
        "detailed:c6" => f.wps = list(d, "wps"),
        "detailed:e2" => {
            f.assemblies = list(d, "assemblies");
            f.parts = list(d, "parts");
        }
        _ => {}
    }
}

/// Step whose completion checks assembly/part IDs against the project registry.
pub const MARK_IDS_STEP: &str = "detailed:e2";
/// Step whose completion writes those IDs to the registry.
pub const RECORD_IDS_STEP: &str = "detailed:e3";
