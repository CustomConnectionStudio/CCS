//! ccs-server – the CCS web app in one executable.
//!
//! Double-click (or run) `ccs-server.exe`: it serves the web UI and the JSON API and
//! opens the browser. Nothing else to install – no Docker, Node or .NET.
//!
//! Settings, first match wins:  command line  >  environment  >  ccs-server.json next to the exe
//!   --root <path>        CCS_ROOT         "root"         project share, e.g. \\fileserver\Projects
//!   --host <ip>          CCS_HOST         "host"         127.0.0.1 (this PC only) or 0.0.0.0 (LAN)
//!   --port <n>           CCS_PORT         "port"         default 8080
//!   --definitions <dir>  CCS_DEFINITIONS  "definitions"  folder with process/*.json overrides
//!   --no-open                                            do not open the browser
//!   --web-dir <dir>                                      serve UI files from disk (development)

use ccs_engine::{Service, ServiceConfig};
use serde::Deserialize;
use std::io::Read;
use std::path::{Path, PathBuf};
use std::sync::Arc;
use tiny_http::{Header, Method, Request, Response, Server};

mod pdf_review;
mod web;

#[derive(Debug, Default, Deserialize)]
struct FileSettings {
    root: Option<PathBuf>,
    host: Option<String>,
    port: Option<u16>,
    definitions: Option<PathBuf>,
}

#[derive(Debug)]
pub struct Settings {
    pub root: Option<PathBuf>,
    pub host: String,
    pub port: u16,
    pub definitions: Option<PathBuf>,
    pub open: bool,
    pub web_dir: Option<PathBuf>,
}

fn settings() -> Result<Settings, String> {
    let exe_dir = std::env::current_exe().ok().and_then(|p| p.parent().map(Path::to_path_buf));
    let file: FileSettings = match exe_dir.as_ref().map(|d| d.join("ccs-server.json")).filter(|p| p.is_file()) {
        Some(p) => {
            let text = std::fs::read_to_string(&p).map_err(|e| format!("{}: {e}", p.display()))?;
            serde_json::from_str(&text).map_err(|e| format!("{}: {e}", p.display()))?
        }
        None => FileSettings::default(),
    };
    let mut s = Settings {
        root: std::env::var_os("CCS_ROOT").map(PathBuf::from).or(file.root),
        host: std::env::var("CCS_HOST").ok().or(file.host).unwrap_or_else(|| "127.0.0.1".into()),
        port: match std::env::var("CCS_PORT") {
            Ok(p) => p.parse().map_err(|_| format!("CCS_PORT is not a port: {p}"))?,
            Err(_) => file.port.unwrap_or(8080),
        },
        definitions: std::env::var_os("CCS_DEFINITIONS").map(PathBuf::from).or(file.definitions),
        open: true,
        web_dir: None,
    };
    let mut args = std::env::args().skip(1);
    while let Some(a) = args.next() {
        let mut val = |name: &str| args.next().ok_or(format!("{name} needs a value"));
        match a.as_str() {
            "--root" => s.root = Some(val("--root")?.into()),
            "--host" => s.host = val("--host")?,
            "--port" => s.port = val("--port")?.parse().map_err(|_| "--port needs a number".to_string())?,
            "--definitions" => s.definitions = Some(val("--definitions")?.into()),
            "--web-dir" => s.web_dir = Some(val("--web-dir")?.into()),
            "--no-open" => s.open = false,
            "-h" | "--help" => {
                println!("{}", include_str!("main.rs").lines().take_while(|l| l.starts_with("//!")).map(|l| l.trim_start_matches("//!").trim_start_matches(' ')).collect::<Vec<_>>().join("\n"));
                std::process::exit(0);
            }
            other => return Err(format!("Unknown option {other} (see --help)")),
        }
    }
    Ok(s)
}

fn json_response(status: u16, body: &serde_json::Value) -> Response<std::io::Cursor<Vec<u8>>> {
    Response::from_data(serde_json::to_vec(body).expect("serialisable"))
        .with_status_code(status)
        .with_header(Header::from_bytes("Content-Type", "application/json; charset=utf-8").unwrap())
        .with_header(Header::from_bytes("Cache-Control", "no-store").unwrap())
}

fn error_body(kind: &str, message: &str) -> serde_json::Value {
    serde_json::json!({ "ok": false, "error": { "kind": kind, "message": message } })
}

pub fn handle(svc: &Service, web_dir: Option<&Path>, mut req: Request) {
    let url = req.url().split('?').next().unwrap_or("/").to_string();
    let response = if let Some(method) = url.strip_prefix("/api/") {
        if method == "inspectPdf" {
            pdf_review::inspect(&mut req)
        } else {
            api(svc, method, &mut req)
        }
    } else if *req.method() == Method::Get || *req.method() == Method::Head {
        web::serve(&url, web_dir)
    } else {
        json_response(405, &error_body("validation", "Method not allowed"))
    };
    let _ = req.respond(response);
}

fn api(svc: &Service, method: &str, req: &mut Request) -> Response<std::io::Cursor<Vec<u8>>> {
    if *req.method() != Method::Post {
        return json_response(405, &error_body("validation", "Use POST"));
    }
    // JSON content type forces a CORS pre-flight for cross-site requests, which we never answer.
    let is_json = req.headers().iter().any(|h| h.field.equiv("Content-Type") && h.value.as_str().starts_with("application/json"));
    if !is_json {
        return json_response(415, &error_body("validation", "Content-Type must be application/json"));
    }
    let mut body = String::new();
    if req.as_reader().take(1_000_001).read_to_string(&mut body).is_err() || body.len() > 1_000_000 {
        return json_response(413, &error_body("validation", "Request body too large or not UTF-8"));
    }
    let args: serde_json::Value = if body.trim().is_empty() {
        serde_json::Value::Array(vec![])
    } else {
        match serde_json::from_str(&body) {
            Ok(v) => v,
            Err(e) => return json_response(400, &error_body("validation", &format!("Invalid JSON: {e}"))),
        }
    };
    let env = svc.call_envelope(method, args);
    let status = match env["error"]["kind"].as_str() {
        None => 200,
        Some("not_found") => 404,
        Some("conflict") => 409,
        Some("busy") => 503,
        Some("io") | Some("internal") => 500,
        Some(_) => 400,
    };
    json_response(status, &env)
}

fn open_browser(url: &str) {
    #[cfg(windows)]
    let r = std::process::Command::new("cmd").args(["/C", "start", "", url]).spawn();
    #[cfg(target_os = "macos")]
    let r = std::process::Command::new("open").arg(url).spawn();
    #[cfg(all(unix, not(target_os = "macos")))]
    let r = std::process::Command::new("xdg-open").arg(url).spawn();
    if r.is_err() {
        println!("Open {url} in your browser.");
    }
}

fn fail(msg: &str) -> ! {
    eprintln!("\nCCS server could not start:\n  {msg}\n");
    #[cfg(windows)]
    {
        // double-clicked: keep the console open so the message can be read
        eprintln!("Press Enter to close.");
        let _ = std::io::stdin().read_line(&mut String::new());
    }
    std::process::exit(1);
}

fn main() {
    let s = settings().unwrap_or_else(|e| fail(&e));
    let Some(root) = s.root.clone() else {
        fail("No project share configured. Set it with --root, the CCS_ROOT variable, or \"root\" in ccs-server.json next to ccs-server.exe.")
    };
    let svc = Service::open(&ServiceConfig { root, definitions_dir: s.definitions.clone() }).unwrap_or_else(|e| fail(&e.message));
    let svc = Arc::new(svc);
    let server = Arc::new(Server::http((s.host.as_str(), s.port)).unwrap_or_else(|e| fail(&format!("Cannot listen on {}:{}: {e}", s.host, s.port))));

    let shown_host = if s.host == "0.0.0.0" { "localhost" } else { &s.host };
    let url = format!("http://{shown_host}:{}/", s.port);
    println!("CCS web app   {url}");
    println!("Project share {}", svc.store.root.display());
    if s.host == "0.0.0.0" {
        println!("Listening on all network interfaces – colleagues can open http://<this-pc-name>:{}/", s.port);
    }
    println!("Close this window to stop the server.");
    if s.open {
        open_browser(&url);
    }

    let web_dir = s.web_dir.map(Arc::new);
    let workers: Vec<_> = (0..8)
        .map(|_| {
            let (server, svc, web_dir) = (server.clone(), svc.clone(), web_dir.clone());
            std::thread::spawn(move || {
                for req in server.incoming_requests() {
                    handle(&svc, web_dir.as_deref().map(PathBuf::as_path), req);
                }
            })
        })
        .collect();
    for w in workers {
        let _ = w.join();
    }
}
