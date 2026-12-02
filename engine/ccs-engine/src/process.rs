//! Definitions the engine runs on, all plain JSON under `process/`:
//!   project_lifecycle_process.json  the flow (diagrams, nodes, edges)
//!   step_forms.json                 what a person enters at each step
//!   folder_layout.json              the folder tree on the project share
//! Defaults are compiled into the binary; a deployment may override any of them
//! with a file of the same name in a config folder (see `Definitions::load`).

use crate::error::{EngineError, Result};
use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::collections::BTreeMap;
use std::path::Path;

pub const DEFAULT_PROCESS: &str = include_str!("../../../process/project_lifecycle_process.json");
pub const DEFAULT_FORMS: &str = include_str!("../../../process/step_forms.json");
pub const DEFAULT_LAYOUT: &str = include_str!("../../../process/folder_layout.json");

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Node {
    pub id: String,
    #[serde(rename = "type")]
    pub kind: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub step: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub group: Option<String>,
    pub label: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Edge {
    pub from: String,
    pub to: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub condition: Option<String>,
    #[serde(default, skip_serializing_if = "std::ops::Not::not")]
    pub dashed: bool,
    #[serde(default, skip_serializing_if = "std::ops::Not::not")]
    pub loop_back: bool,
}

impl Edge {
    /// Flow edge = solid, or any loop-back (wait/rework loop). Anything else is a hand-off.
    pub fn is_flow(&self) -> bool {
        !self.dashed || self.loop_back
    }
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Group {
    pub id: String,
    pub label: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Diagram {
    pub id: String,
    pub title: String,
    #[serde(default)]
    pub groups: Vec<Group>,
    pub nodes: Vec<Node>,
    pub edges: Vec<Edge>,
}

impl Diagram {
    pub fn node(&self, id: &str) -> Option<&Node> {
        self.nodes.iter().find(|n| n.id == id)
    }
    pub fn flow_out<'a>(&'a self, id: &'a str) -> impl Iterator<Item = &'a Edge> + 'a {
        self.edges.iter().filter(move |e| e.from == id && e.is_flow())
    }
    pub fn handoff_out<'a>(&'a self, id: &'a str) -> impl Iterator<Item = &'a Edge> + 'a {
        self.edges.iter().filter(move |e| e.from == id && !e.is_flow())
    }
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct DocumentMeta {
    pub title: String,
    pub intro: String,
    pub legend: String,
    pub notes_heading: String,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Process {
    pub name: String,
    pub version: String,
    pub document: DocumentMeta,
    pub interpretation_notes: Vec<String>,
    pub diagrams: Vec<Diagram>,
}

impl Process {
    pub fn diagram(&self, id: &str) -> Result<&Diagram> {
        self.diagrams
            .iter()
            .find(|d| d.id == id)
            .ok_or_else(|| EngineError::not_found(format!("Unknown diagram {id}")))
    }
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct FieldDef {
    pub name: String,
    /// text | number | textarea | list | check
    #[serde(rename = "type")]
    pub kind: String,
    pub label: String,
    #[serde(default, skip_serializing_if = "std::ops::Not::not")]
    pub required: bool,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub min: Option<f64>,
    /// Prefill source: "scope" | "prj" | "es" | "fields.quantity" ...
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub from: Option<String>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct SideTrack {
    pub diagram: String,
    pub start: String,
}

/// Completing the step starts an AI review track (diagram SP-08) for one output.
#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct ReviewTrigger {
    /// Review id, referenced by `review_gates` (e.g. "prelim-sd").
    pub review: String,
    /// What is reviewed, shown to people and to the AI.
    pub label: String,
    /// Folders (relative to the phase) holding the output.
    #[serde(default)]
    pub dirs: Vec<String>,
}

/// Diagram used for AI review tracks.
pub const REVIEW_DIAGRAM: &str = "SP-08";

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Forms {
    #[serde(default)]
    pub side_tracks: BTreeMap<String, SideTrack>,
    /// step key -> review started when that step completes
    #[serde(default)]
    pub review_triggers: BTreeMap<String, ReviewTrigger>,
    /// step key -> review ids that must be finished (or waived) before the step completes
    #[serde(default)]
    pub review_gates: BTreeMap<String, Vec<String>>,
    pub steps: BTreeMap<String, Vec<FieldDef>>,
}

impl Forms {
    pub fn fields(&self, diagram: &str, node: &str) -> &[FieldDef] {
        self.steps.get(&format!("{diagram}:{node}")).map(Vec::as_slice).unwrap_or(&[])
    }
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Evidence {
    pub dir: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub ext: Option<Vec<String>>,
    #[serde(default, skip_serializing_if = "std::ops::Not::not")]
    pub recursive: bool,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Layout {
    pub project_folder: String,
    pub project_folder_no_prj: String,
    pub phase_folder: String,
    pub app_folder: String,
    pub state_file: String,
    pub registry_file: String,
    pub subfolders: Vec<String>,
    #[serde(default)]
    pub evidence: BTreeMap<String, Evidence>,
}

/// Process + forms + layout, plus the raw process JSON (served to UIs unchanged).
#[derive(Debug, Clone)]
pub struct Definitions {
    pub process: Process,
    pub process_raw: Value,
    pub forms: Forms,
    pub layout: Layout,
}

fn parse<T: serde::de::DeserializeOwned>(what: &str, text: &str) -> Result<T> {
    serde_json::from_str(text).map_err(|e| EngineError::validation(format!("Invalid {what}: {e}")))
}

impl Definitions {
    pub fn from_strs(process: &str, forms: &str, layout: &str) -> Result<Self> {
        Ok(Self {
            process: parse("project_lifecycle_process.json", process)?,
            process_raw: parse("project_lifecycle_process.json", process)?,
            forms: parse("step_forms.json", forms)?,
            layout: parse("folder_layout.json", layout)?,
        })
    }

    pub fn builtin() -> Self {
        Self::from_strs(DEFAULT_PROCESS, DEFAULT_FORMS, DEFAULT_LAYOUT).expect("built-in definitions are valid")
    }

    /// Built-in defaults, each replaced by `<dir>/<file>` when that file exists.
    pub fn load(dir: Option<&Path>) -> Result<Self> {
        let read = |name: &str, default: &'static str| -> Result<String> {
            match dir.map(|d| d.join(name)).filter(|p| p.is_file()) {
                Some(p) => std::fs::read_to_string(&p).map_err(|e| EngineError::io(p.display(), &e)),
                None => Ok(default.to_string()),
            }
        };
        Self::from_strs(
            &read("project_lifecycle_process.json", DEFAULT_PROCESS)?,
            &read("step_forms.json", DEFAULT_FORMS)?,
            &read("folder_layout.json", DEFAULT_LAYOUT)?,
        )
    }
}
