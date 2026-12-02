//! Mermaid text for the docs (docs/project_lifecycle.md) and for the live
//! diagrams in the web UI / WPF app (same generator, plus per-node state styles).

use crate::error::{EngineError, Result};
use crate::process::{Definitions, Diagram, Node, Process};
use crate::run::Run;
use crate::workflow::is_ready;
use std::collections::BTreeMap;

pub const CLASS_DEFS: [(&str, &str); 9] = [
    ("p1", "fill:#E3F2FD,stroke:#1565C0"),
    ("p2", "fill:#FFF3E0,stroke:#E65100"),
    ("p3", "fill:#E8F5E9,stroke:#2E7D32"),
    ("p4", "fill:#F3E5F5,stroke:#6A1B9A"),
    ("dec", "fill:#FFFDE7,stroke:#F9A825"),
    ("term", "fill:#263238,stroke:#263238,color:#fff"),
    ("ext", "fill:#F5F5F5,stroke:#757575,stroke-dasharray:5 5"),
    ("phase", "fill:#FFFFFF,stroke:#37474F,text-align:left"),
    ("ai", "fill:#EDE7F6,stroke:#4527A0,stroke-dasharray:3 3"),
];

pub const STYLE_READY: &str = "stroke:#D32F2F,stroke-width:4px";
pub const STYLE_WAITING: &str = "stroke:#D32F2F,stroke-width:3px,stroke-dasharray:6 4";
pub const STYLE_DONE: &str = "stroke:#2E7D32,stroke-width:3px";

fn shape(kind: &str) -> (&'static str, &'static str) {
    match kind {
        "term" => ("([", "])"),
        "dec" => ("{", "}"),
        "sub" => ("[[", "]]"),
        "doc" => ("[/", "/]"),
        "database" => ("[(", ")]"),
        _ => ("[", "]"),
    }
}

fn esc(s: &str) -> String {
    s.replace('"', "#quot;").replace('\n', "<br/>")
}

/// Mermaid flowchart for one diagram. `styles` adds `style n_<id> ...` lines (live state).
pub fn to_mermaid(dg: &Diagram, styles: &BTreeMap<String, &str>) -> String {
    let dir = if dg.id == "overview" { "LR" } else { "TD" };
    let mut out = vec![format!("flowchart {dir}")];
    let node_line = |n: &Node, indent: &str| {
        let (o, c) = shape(&n.kind);
        format!("{indent}n_{}{o}\"{}\"{c}", n.id, esc(&n.label))
    };
    for n in dg.nodes.iter().filter(|n| n.group.is_none()) {
        out.push(node_line(n, "    "));
    }
    for g in &dg.groups {
        out.push(format!("    subgraph g_{}[\"{}\"]", g.id, esc(&g.label)));
        out.push("        direction TB".into());
        for n in dg.nodes.iter().filter(|n| n.group.as_deref() == Some(&g.id)) {
            out.push(node_line(n, "        "));
        }
        out.push("    end".into());
    }
    for e in &dg.edges {
        let arrow = if e.dashed || e.loop_back { "-.->" } else { "-->" };
        let cond = e.condition.as_ref().map(|c| format!("|{c}|")).unwrap_or_default();
        out.push(format!("    n_{} {arrow}{cond} n_{}", e.from, e.to));
    }
    for (name, def) in CLASS_DEFS {
        out.push(format!("    classDef {name} {def}"));
    }
    for (name, _) in CLASS_DEFS {
        let ids: Vec<String> = dg.nodes.iter().filter(|n| n.kind == name).map(|n| format!("n_{}", n.id)).collect();
        if !ids.is_empty() {
            out.push(format!("    class {} {name}", ids.join(",")));
        }
    }
    for (id, style) in styles {
        out.push(format!("    style n_{id} {style}"));
    }
    out.join("\n")
}

/// Diagram of one track of a run: done steps green, current red, waiting dashed.
pub fn run_diagram(defs: &Definitions, run: &Run, track_id: &str) -> Result<String> {
    let track = run
        .track(track_id)
        .ok_or_else(|| EngineError::not_found(format!("Unknown track {track_id}")))?;
    let dg = defs.process.diagram(&track.diagram)?;
    let mut styles: BTreeMap<String, &str> = BTreeMap::new();
    for h in run.history.iter().filter(|h| h.track == track_id) {
        styles.insert(h.node.clone(), STYLE_DONE);
    }
    for id in &track.active {
        styles.insert(id.clone(), if is_ready(dg, track, id) { STYLE_READY } else { STYLE_WAITING });
    }
    Ok(to_mermaid(dg, &styles))
}

/// Full Markdown document with every diagram (docs/project_lifecycle.md).
pub fn to_markdown(p: &Process) -> String {
    let d = &p.document;
    let mut parts = vec![
        format!("# {}", d.title),
        String::new(),
        format!("> {}", d.intro),
        String::new(),
        d.legend.clone(),
        String::new(),
        format!("## {}", d.notes_heading),
        String::new(),
    ];
    for (i, n) in p.interpretation_notes.iter().enumerate() {
        parts.push(format!("{}. {n}", i + 1));
    }
    parts.push(String::new());
    for dg in &p.diagrams {
        parts.push(format!("## {}", dg.title));
        parts.push(String::new());
        parts.push("```mermaid".into());
        parts.push(to_mermaid(dg, &BTreeMap::new()));
        parts.push("```".into());
        parts.push(String::new());
    }
    parts.join("\n")
}
