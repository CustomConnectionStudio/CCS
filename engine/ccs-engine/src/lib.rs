//! CCS project life-cycle engine.
//!
//! * `process`  – definitions loaded from `process/*.json` (built in, overridable)
//! * `workflow` – pure flow rules: create a phase, list pending steps, complete a step
//! * `rules`    – step guards and effects
//! * `store`    – the project share (network drive) as the database
//! * `service`  – JSON dispatcher shared by the web server and the WPF app (FFI)
//! * `mermaid`  – diagrams for docs and live state

pub mod error;
pub mod mermaid;
pub mod process;
pub mod rules;
pub mod run;
pub mod service;
pub mod store;
pub mod workflow;

pub use error::{EngineError, Result};
pub use service::{Service, ServiceConfig};
