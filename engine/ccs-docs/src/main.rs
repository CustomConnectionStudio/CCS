//! Regenerates docs/project_lifecycle.md from process/project_lifecycle_process.json.
//!
//!   cargo run -p ccs-docs            write the file
//!   cargo run -p ccs-docs -- --check exit 1 if the file is out of date (used in CI)

use ccs_engine::mermaid::to_markdown;
use ccs_engine::process::Definitions;
use std::path::Path;
use std::process::ExitCode;

fn main() -> ExitCode {
    let repo = Path::new(env!("CARGO_MANIFEST_DIR")).join("../..");
    let defs = match Definitions::load(Some(&repo.join("process"))) {
        Ok(d) => d,
        Err(e) => {
            eprintln!("{e}");
            return ExitCode::FAILURE;
        }
    };
    let md = to_markdown(&defs.process);
    let file = repo.join("docs/project_lifecycle.md");
    if std::env::args().any(|a| a == "--check") {
        if std::fs::read_to_string(&file).ok().as_deref() != Some(md.as_str()) {
            eprintln!("out of date: {} – run `cargo run -p ccs-docs` and commit", file.display());
            return ExitCode::FAILURE;
        }
        return ExitCode::SUCCESS;
    }
    if let Err(e) = std::fs::create_dir_all(repo.join("docs")).and_then(|_| std::fs::write(&file, md)) {
        eprintln!("{}: {e}", file.display());
        return ExitCode::FAILURE;
    }
    println!("wrote {}", file.display());
    ExitCode::SUCCESS
}
