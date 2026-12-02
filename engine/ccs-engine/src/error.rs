use serde::Serialize;
use std::fmt;

/// Every user-facing failure (validation, guard, conflict, not found, disk) is an
/// `EngineError`. The web UI and the WPF app show `message` as-is.
#[derive(Debug, Clone, Serialize, PartialEq, Eq)]
pub struct EngineError {
    /// "validation" | "not_found" | "conflict" | "busy" | "io" | "internal"
    pub kind: &'static str,
    pub message: String,
}

impl EngineError {
    pub fn new(kind: &'static str, message: impl Into<String>) -> Self {
        Self { kind, message: message.into() }
    }
    pub fn validation(message: impl Into<String>) -> Self {
        Self::new("validation", message)
    }
    pub fn not_found(message: impl Into<String>) -> Self {
        Self::new("not_found", message)
    }
    pub fn conflict(message: impl Into<String>) -> Self {
        Self::new("conflict", message)
    }
    pub fn io(what: impl fmt::Display, e: &std::io::Error) -> Self {
        Self::new("io", format!("Disk access error ({what}): {e}"))
    }
}

impl fmt::Display for EngineError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        f.write_str(&self.message)
    }
}

impl std::error::Error for EngineError {}

pub type Result<T> = std::result::Result<T, EngineError>;
