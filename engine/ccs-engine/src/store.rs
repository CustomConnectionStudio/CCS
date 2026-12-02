//! Storage on the project share (network drive). The folder tree IS the database:
//!
//! ```text
//! <root>/<project>/_ccs/id-registry.json          released assembly/part IDs of the project
//! <root>/<project>/<phase>/_ccs/lifecycle.json    state of one ES phase
//! <root>/<project>/<phase>/<subfolders...>        working folders created with the phase
//! ```
//!
//! Several people (web server, WPF apps) may work on the same share at once, so:
//!  * every read goes to disk – no cached state is trusted across calls,
//!  * writes are atomic (temp file + rename) and run under a lock file per project,
//!  * lifecycle.json carries `rev`; a save based on an older rev is rejected.

use crate::error::{EngineError, Result};
use crate::process::Layout;
use crate::run::Run;
use crate::workflow::IdRecord;
use serde::{de::DeserializeOwned, Serialize};
use std::collections::HashMap;
use std::fs::{self, OpenOptions};
use std::io::{ErrorKind, Write};
use std::path::{Path, PathBuf};
use std::sync::Mutex;
use std::time::{Duration, Instant, SystemTime};

/// Windows/SMB-safe single path segment.
pub fn safe_segment(s: &str) -> Result<String> {
    let cleaned: String = s
        .chars()
        .map(|c| if matches!(c, '<' | '>' | ':' | '"' | '/' | '\\' | '|' | '?' | '*') || c.is_control() { '_' } else { c })
        .collect();
    let out = cleaned.trim().trim_end_matches(['.', ' ']).to_string();
    const RESERVED: [&str; 22] = [
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3",
        "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];
    if out.is_empty() || out == "." || out == ".." || RESERVED.contains(&out.to_ascii_uppercase().as_str()) {
        return Err(EngineError::validation(format!("Invalid folder name: \"{s}\"")));
    }
    Ok(out)
}

fn fill(template: &str, prj: &str, es: &str, location: &str) -> Result<PathBuf> {
    let mut p = PathBuf::new();
    for part in template.split('/') {
        let v = part.replace("{prj}", prj).replace("{es}", es).replace("{location}", location);
        p.push(safe_segment(&v)?);
    }
    Ok(p)
}

fn read_json<T: DeserializeOwned>(file: &Path) -> Result<T> {
    let text = fs::read_to_string(file).map_err(|e| EngineError::io(file.display(), &e))?;
    serde_json::from_str(&text).map_err(|e| EngineError::new("io", format!("Corrupt file {}: {e}", file.display())))
}

fn read_json_or<T: DeserializeOwned>(file: &Path, default: T) -> Result<T> {
    match fs::metadata(file) {
        Err(e) if e.kind() == ErrorKind::NotFound => Ok(default),
        _ => read_json(file),
    }
}

fn write_json_atomic<T: Serialize>(file: &Path, value: &T) -> Result<()> {
    let tmp = file.with_extension(format!("{}.{}.tmp", std::process::id(), uuid::Uuid::new_v4().simple()));
    let text = serde_json::to_string_pretty(value).expect("serialisable");
    let write = || -> std::io::Result<()> {
        let mut f = fs::File::create(&tmp)?;
        f.write_all(text.as_bytes())?;
        f.sync_all()?;
        fs::rename(&tmp, file)
    };
    write().map_err(|e| {
        let _ = fs::remove_file(&tmp);
        EngineError::io(file.display(), &e)
    })
}

/// Lock file held for the duration of a project update. Removed on drop.
struct ProjectLock(PathBuf);

impl Drop for ProjectLock {
    fn drop(&mut self) {
        let _ = fs::remove_file(&self.0);
    }
}

pub struct FolderStore {
    pub root: PathBuf,
    pub layout: Layout,
    pub lock_timeout: Duration,
    pub stale_lock: Duration,
    index: Mutex<HashMap<String, PathBuf>>, // run id -> phase dir; rebuilt on miss
}

impl FolderStore {
    pub fn new(root: impl Into<PathBuf>, layout: Layout) -> Result<Self> {
        let root = root.into();
        if root.as_os_str().is_empty() {
            return Err(EngineError::validation("Project root folder is not configured."));
        }
        if !root.is_dir() {
            return Err(EngineError::not_found(format!("Project root folder not found: {}", root.display())));
        }
        Ok(Self { root, layout, lock_timeout: Duration::from_secs(10), stale_lock: Duration::from_secs(60), index: Mutex::new(HashMap::new()) })
    }

    pub fn project_dir(&self, prj: &str, es: &str, location: &str) -> Result<PathBuf> {
        let tpl = if prj.is_empty() { &self.layout.project_folder_no_prj } else { &self.layout.project_folder };
        Ok(self.root.join(fill(tpl, prj, es, location)?))
    }
    pub fn phase_dir(&self, run: &Run) -> Result<PathBuf> {
        Ok(self.project_dir(&run.prj, &run.es, &run.location)?.join(fill(&self.layout.phase_folder, &run.prj, &run.es, &run.location)?))
    }
    fn state_file(&self, phase_dir: &Path) -> PathBuf {
        phase_dir.join(&self.layout.app_folder).join(&self.layout.state_file)
    }
    fn registry_file(&self, project_dir: &Path) -> PathBuf {
        project_dir.join(&self.layout.app_folder).join(&self.layout.registry_file)
    }
    fn rel(&self, p: &Path) -> String {
        p.strip_prefix(&self.root).unwrap_or(p).to_string_lossy().replace('\\', "/")
    }

    fn lock(&self, project_dir: &Path) -> Result<ProjectLock> {
        let dir = project_dir.join(&self.layout.app_folder);
        fs::create_dir_all(&dir).map_err(|e| EngineError::io(dir.display(), &e))?;
        let path = dir.join(".lock");
        let deadline = Instant::now() + self.lock_timeout;
        loop {
            match OpenOptions::new().write(true).create_new(true).open(&path) {
                Ok(mut f) => {
                    let _ = writeln!(f, "{{\"pid\":{},\"host\":\"{}\"}}", std::process::id(), hostname());
                    return Ok(ProjectLock(path));
                }
                Err(e) if e.kind() == ErrorKind::AlreadyExists => {
                    let age = fs::metadata(&path)
                        .and_then(|m| m.modified())
                        .ok()
                        .and_then(|t| SystemTime::now().duration_since(t).ok())
                        .unwrap_or_default();
                    if age > self.stale_lock {
                        let _ = fs::remove_file(&path);
                        continue;
                    }
                    if Instant::now() > deadline {
                        return Err(EngineError::new("busy", "Someone else is updating this project. Try again in a moment."));
                    }
                    std::thread::sleep(Duration::from_millis(100 + (std::process::id() % 7) as u64 * 20));
                }
                Err(e) => return Err(EngineError::io(path.display(), &e)),
            }
        }
    }

    /// Phase folders that contain `_ccs/<stateFile>`, searched to the depth the layout implies.
    fn scan(&self) -> Vec<PathBuf> {
        let depth = |t: &str| t.split('/').count();
        let max_depth = depth(&self.layout.project_folder).max(depth(&self.layout.project_folder_no_prj)) + depth(&self.layout.phase_folder);
        let mut found = vec![];
        let mut stack = vec![(self.root.clone(), 0usize)];
        while let Some((dir, d)) = stack.pop() {
            if d > 0 && self.state_file(&dir).is_file() {
                found.push(dir);
                continue;
            }
            if d >= max_depth {
                continue;
            }
            let Ok(entries) = fs::read_dir(&dir) else { continue };
            for e in entries.flatten() {
                let name = e.file_name().to_string_lossy().to_string();
                if name == self.layout.app_folder || name.starts_with('.') {
                    continue;
                }
                if e.file_type().map(|t| t.is_dir()).unwrap_or(false) {
                    stack.push((e.path(), d + 1));
                }
            }
        }
        found.sort();
        found
    }

    pub fn list_runs(&self) -> Vec<Run> {
        let mut runs = vec![];
        let mut index = HashMap::new();
        for dir in self.scan() {
            // unreadable / half-written file: skip; it shows up on the next scan
            if let Ok(mut run) = read_json::<Run>(&self.state_file(&dir)) {
                run.folder = Some(self.rel(&dir));
                index.insert(run.id.clone(), dir);
                runs.push(run);
            }
        }
        *self.index.lock().unwrap() = index;
        runs
    }

    fn dir_of(&self, id: &str) -> Result<PathBuf> {
        let cached = self.index.lock().unwrap().get(id).cloned();
        if let Some(d) = cached.filter(|d| self.state_file(d).is_file()) {
            return Ok(d);
        }
        self.list_runs();
        self.index.lock().unwrap().get(id).cloned().ok_or_else(|| EngineError::not_found("Phase not found."))
    }

    pub fn get_run(&self, id: &str) -> Result<Run> {
        let dir = self.dir_of(id)?;
        let mut run: Run = read_json(&self.state_file(&dir))?;
        run.folder = Some(self.rel(&dir));
        Ok(run)
    }

    /// Create the phase folder tree and its lifecycle.json.
    pub fn create_run(&self, mut run: Run) -> Result<Run> {
        let pdir = self.project_dir(&run.prj, &run.es, &run.location)?;
        let dir = self.phase_dir(&run)?;
        let _lock = self.lock(&pdir)?;
        if self.state_file(&dir).exists() {
            return Err(EngineError::conflict(format!("Phase {} already exists in {}.", run.es, self.rel(&pdir))));
        }
        for sub in self.layout.subfolders.iter().map(String::as_str).chain([self.layout.app_folder.as_str()]) {
            let p = sub.split('/').fold(dir.clone(), |acc, s| acc.join(s));
            fs::create_dir_all(&p).map_err(|e| EngineError::io(p.display(), &e))?;
        }
        run.rev = 1;
        run.folder = None;
        write_json_atomic(&self.state_file(&dir), &run)?;
        self.index.lock().unwrap().insert(run.id.clone(), dir.clone());
        run.folder = Some(self.rel(&dir));
        Ok(run)
    }

    /// Read-modify-write one phase under the project lock.
    /// `mutate(fresh_run, registry)` returns the new run and registry rows to append.
    pub fn update<T>(
        &self,
        id: &str,
        expected_rev: Option<u64>,
        mutate: impl FnOnce(&Run, &[IdRecord]) -> Result<(Run, Vec<IdRecord>, T)>,
    ) -> Result<(Run, T)> {
        let dir = self.dir_of(id)?;
        let peek: Run = read_json(&self.state_file(&dir))?;
        let pdir = self.project_dir(&peek.prj, &peek.es, &peek.location)?;
        let _lock = self.lock(&pdir)?;
        let fresh: Run = read_json(&self.state_file(&dir))?;
        if expected_rev.is_some_and(|r| r != fresh.rev) {
            return Err(EngineError::conflict("This phase was just updated by someone else. Reload and try again."));
        }
        let reg_file = self.registry_file(&pdir);
        let registry: Vec<IdRecord> = read_json_or(&reg_file, vec![])?;
        let (mut run, add, extra) = mutate(&fresh, &registry)?;
        run.rev = fresh.rev + 1;
        run.folder = None;
        write_json_atomic(&self.state_file(&dir), &run)?;
        if !add.is_empty() {
            let mut all = registry;
            all.extend(add);
            write_json_atomic(&reg_file, &all)?;
        }
        run.folder = Some(self.rel(&dir));
        Ok((run, extra))
    }

    pub fn registry(&self) -> Result<Vec<IdRecord>> {
        let mut projects: Vec<PathBuf> = vec![];
        for r in self.list_runs() {
            let p = self.project_dir(&r.prj, &r.es, &r.location)?;
            if !projects.contains(&p) {
                projects.push(p);
            }
        }
        let mut all = vec![];
        for p in projects {
            all.extend(read_json_or::<Vec<IdRecord>>(&self.registry_file(&p), vec![])?);
        }
        Ok(all)
    }

    /// Files backing a step (layout.evidence). Shown in the UIs as a count + folder path.
    pub fn evidence(&self, run: &Run, step_key: &str) -> Option<serde_json::Value> {
        let ev = self.layout.evidence.get(step_key)?;
        let dir = self.phase_dir(run).ok()?;
        let base = ev.dir.split('/').fold(dir, |acc, s| acc.join(s));
        let exts: Option<Vec<String>> = ev.ext.as_ref().map(|v| v.iter().map(|x| x.trim_start_matches('.').to_ascii_lowercase()).collect());
        let mut count = 0usize;
        let mut stack = vec![base.clone()];
        while let Some(d) = stack.pop() {
            let Ok(entries) = fs::read_dir(&d) else { continue };
            for e in entries.flatten() {
                let path = e.path();
                let name = e.file_name().to_string_lossy().to_string();
                let Ok(ft) = e.file_type() else { continue };
                if ft.is_file() && !name.starts_with("~$") {
                    let ext = path.extension().map(|x| x.to_string_lossy().to_ascii_lowercase()).unwrap_or_default();
                    if exts.as_ref().is_none_or(|v| v.contains(&ext)) {
                        count += 1;
                    }
                } else if ft.is_dir() && ev.recursive {
                    stack.push(path);
                }
            }
        }
        Some(serde_json::json!({ "dir": ev.dir, "path": base.to_string_lossy(), "count": count, "ext": ev.ext }))
    }
}

fn hostname() -> String {
    std::env::var("COMPUTERNAME").or_else(|_| std::env::var("HOSTNAME")).unwrap_or_default()
}
