//! State of one phase (ES-#) as stored in `<phase>/_ccs/lifecycle.json`.

use serde::{Deserialize, Serialize};
use serde_json::{Map, Value};

#[derive(Debug, Clone, Default, Deserialize, Serialize, PartialEq)]
#[serde(rename_all = "camelCase")]
pub struct Fields {
    pub quantity: Option<f64>,
    #[serde(rename = "quantityTBD")]
    pub quantity_tbd: bool,
    pub gp: Option<f64>,
    #[serde(default)]
    pub wps: Vec<String>,
    #[serde(default)]
    pub assemblies: Vec<String>,
    #[serde(default)]
    pub parts: Vec<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub weld_count: Option<f64>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub quoting_package: Option<String>,
}

impl Fields {
    pub fn quantity_ready(&self) -> bool {
        self.quantity.is_some() && !self.quantity_tbd
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Deserialize, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum TrackStatus {
    Active,
    Done,
    Cancelled,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Track {
    pub id: String,
    pub diagram: String,
    pub active: Vec<String>,
    pub status: TrackStatus,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub started_at: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub ended_at: Option<String>,
    /// Extra data for the track, e.g. the review id, label and folders of an AI review.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub context: Option<serde_json::Value>,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct HistoryEntry {
    pub at: String,
    pub track: String,
    pub diagram: String,
    pub node: String,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub choice: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub data: Option<Map<String, Value>>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub user: Option<String>,
    #[serde(default, skip_serializing_if = "std::ops::Not::not")]
    pub auto: bool,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
pub struct Handoff {
    pub at: String,
    pub from: String,
    pub to: String,
    pub label: String,
    #[serde(rename = "ref")]
    pub reference: Map<String, Value>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Deserialize, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum RunStatus {
    Active,
    Completed,
}

#[derive(Debug, Clone, Deserialize, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Run {
    /// Schema version of lifecycle.json.
    #[serde(default = "schema_v1")]
    pub schema: u32,
    pub id: String,
    pub location: String,
    pub prj: String,
    pub es: String,
    pub scope: String,
    pub created_at: String,
    pub updated_at: String,
    pub status: RunStatus,
    pub fields: Fields,
    pub tracks: Vec<Track>,
    pub history: Vec<HistoryEntry>,
    pub handoffs: Vec<Handoff>,
    /// Bumped on every save; used to detect concurrent edits on the share.
    #[serde(default)]
    pub rev: u64,
    /// Phase folder relative to the share root. Filled on read, never stored.
    #[serde(default, skip_deserializing, skip_serializing_if = "Option::is_none")]
    pub folder: Option<String>,
}

fn schema_v1() -> u32 {
    1
}

impl Run {
    /// Project key used for ID uniqueness: PRJ-# when set, else the phase code.
    pub fn id_key(&self) -> &str {
        if self.prj.is_empty() { &self.es } else { &self.prj }
    }
    pub fn track(&self, id: &str) -> Option<&Track> {
        self.tracks.iter().find(|t| t.id == id)
    }
}
