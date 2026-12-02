//! The single entry point both front-ends use:
//!   ccs-server (web)  → POST /api/<method>  with a JSON array of arguments
//!   ccs-ffi (WPF)     → ccs_call(handle, "<method>", "<json args>")
//! Both go through `Service::call`, so the web app and the desktop app can never drift apart.

use crate::error::{EngineError, Result};
use crate::mermaid;
use crate::process::Definitions;
use crate::run::Run;
use crate::store::FolderStore;
use crate::workflow::{self, Action, Effect, IdRecord, NewRun};
use serde_json::{json, Value};
use std::path::PathBuf;

pub const METHODS: &[&str] = &[
    "getConfig",
    "getProcess",
    "listRuns",
    "getRun",
    "createRun",
    "completeStep",
    "getRegistry",
    "runDiagram",
    "processDiagram",
];

pub struct Service {
    pub defs: Definitions,
    pub store: FolderStore,
}

#[derive(Debug, Clone, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ServiceConfig {
    /// Share root, e.g. `\\fileserver\Projects` or `P:\Projects`.
    pub root: PathBuf,
    /// Optional folder holding overrides of the process/*.json definitions.
    #[serde(default)]
    pub definitions_dir: Option<PathBuf>,
}

impl Service {
    pub fn open(cfg: &ServiceConfig) -> Result<Self> {
        let defs = Definitions::load(cfg.definitions_dir.as_deref())?;
        let store = FolderStore::new(&cfg.root, defs.layout.clone())?;
        Ok(Self { defs, store })
    }

    pub fn with(defs: Definitions, store: FolderStore) -> Self {
        Self { defs, store }
    }

    fn detail(&self, run: Run) -> Result<Value> {
        let mut pending = workflow::pending_steps(&self.defs, &run)?;
        for p in &mut pending {
            p.evidence = self.store.evidence(&run, &format!("{}:{}", p.diagram, p.node.id));
        }
        Ok(json!({ "run": run, "pending": pending }))
    }

    fn summary(&self, r: &Run) -> Value {
        let active: Vec<Value> = r
            .tracks
            .iter()
            .filter(|t| t.status == crate::run::TrackStatus::Active)
            .flat_map(|t| {
                let dg = self.defs.process.diagram(&t.diagram).ok();
                t.active.iter().map(move |n| {
                    json!({ "track": t.id, "node": n, "label": dg.and_then(|d| d.node(n)).map(|x| x.label.replace('\n', " ")) })
                })
            })
            .collect();
        json!({
            "id": r.id, "location": r.location, "prj": r.prj, "es": r.es, "status": r.status,
            "phase": workflow::current_phase(&self.defs, r), "active": active,
            "quantityTBD": r.fields.quantity_tbd, "folder": r.folder,
            "createdAt": r.created_at, "updatedAt": r.updated_at, "rev": r.rev,
        })
    }

    pub fn list_runs(&self) -> Vec<Value> {
        let mut runs = self.store.list_runs();
        runs.sort_by(|a, b| b.updated_at.cmp(&a.updated_at));
        runs.iter().map(|r| self.summary(r)).collect()
    }

    pub fn get_run(&self, id: &str) -> Result<Value> {
        self.detail(self.store.get_run(id)?)
    }

    pub fn create_run(&self, input: NewRun) -> Result<Value> {
        let run = workflow::create_run(&self.defs, uuid::Uuid::new_v4().to_string(), input, &workflow::now())?;
        self.detail(self.store.create_run(run)?)
    }

    pub fn complete_step(&self, id: &str, action: Action) -> Result<Value> {
        let (run, effects) = self.store.update(id, action.rev, |fresh, registry| {
            let at = workflow::now();
            let (run, effects) = workflow::complete(&self.defs, fresh, &action, registry, &at)?;
            let mut add = vec![];
            for e in &effects {
                if let Effect::RegisterIds { key, assemblies, parts } = e {
                    let row = |kind: &str, x: &String| IdRecord { key: key.clone(), kind: kind.into(), id: x.clone(), run_id: run.id.clone(), es: run.es.clone(), at: at.clone() };
                    add.extend(assemblies.iter().map(|x| row("assembly", x)));
                    add.extend(parts.iter().map(|x| row("part", x)));
                }
            }
            Ok((run, add, effects))
        })?;
        let mut out = self.detail(run)?;
        out["effects"] = json!(effects);
        Ok(out)
    }

    pub fn registry(&self, key: Option<&str>) -> Result<Vec<IdRecord>> {
        Ok(self.store.registry()?.into_iter().filter(|r| key.is_none_or(|k| r.key == k)).collect())
    }

    /// JSON-in / JSON-out dispatcher shared by HTTP and FFI. `args` is a JSON array.
    pub fn call(&self, method: &str, args: Value) -> Result<Value> {
        let args = match args {
            Value::Array(a) => a,
            Value::Null => vec![],
            other => vec![other],
        };
        let arg = |i: usize| args.get(i).cloned().unwrap_or(Value::Null);
        let str_arg = |i: usize, name: &str| -> Result<String> {
            arg(i).as_str().map(str::to_string).ok_or_else(|| EngineError::validation(format!("Missing argument: {name}")))
        };
        let parse = |i: usize, name: &str| -> Result<Value> {
            match arg(i) {
                Value::Null => Err(EngineError::validation(format!("Missing argument: {name}"))),
                v => Ok(v),
            }
        };
        let bad = |e: serde_json::Error| EngineError::validation(format!("Invalid argument: {e}"));
        match method {
            "getConfig" => Ok(json!({
                "root": self.store.root.to_string_lossy(),
                "layout": self.defs.layout,
                "version": env!("CARGO_PKG_VERSION"),
                "methods": METHODS,
            })),
            "getProcess" => Ok(self.defs.process_raw.clone()),
            "listRuns" => Ok(json!(self.list_runs())),
            "getRun" => self.get_run(&str_arg(0, "id")?),
            "createRun" => self.create_run(serde_json::from_value(parse(0, "input")?).map_err(bad)?),
            "completeStep" => self.complete_step(&str_arg(0, "id")?, serde_json::from_value(parse(1, "action")?).map_err(bad)?),
            "getRegistry" => Ok(json!(self.registry(arg(0).as_str())?)),
            "runDiagram" => {
                let run = self.store.get_run(&str_arg(0, "id")?)?;
                let track = arg(1).as_str().unwrap_or("main").to_string();
                Ok(Value::String(mermaid::run_diagram(&self.defs, &run, &track)?))
            }
            "processDiagram" => {
                let dg = self.defs.process.diagram(&str_arg(0, "diagramId")?)?;
                Ok(Value::String(mermaid::to_mermaid(dg, &Default::default())))
            }
            other => Err(EngineError::not_found(format!("Unknown method: {other}"))),
        }
    }

    /// `call` wrapped in the envelope both transports return: {"ok":true,"data":..} | {"ok":false,"error":{..}}
    pub fn call_envelope(&self, method: &str, args: Value) -> Value {
        match self.call(method, args) {
            Ok(data) => json!({ "ok": true, "data": data }),
            Err(e) => json!({ "ok": false, "error": e }),
        }
    }
}
