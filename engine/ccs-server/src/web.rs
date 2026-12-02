//! Static web UI. Files under /web are compiled into the executable, so
//! ccs-server.exe is the only file to deploy. `--web-dir` serves them from disk instead.

use std::io::Cursor;
use std::path::Path;
use tiny_http::{Header, Response};

const FILES: &[(&str, &[u8])] = &[
    ("/index.html", include_bytes!("../../../web/index.html")),
    ("/app.js", include_bytes!("../../../web/app.js")),
    ("/style.css", include_bytes!("../../../web/style.css")),
    ("/vendor/mermaid.min.js", include_bytes!("../../../web/vendor/mermaid.min.js")),
];

fn mime(path: &str) -> &'static str {
    match path.rsplit('.').next() {
        Some("html") => "text/html; charset=utf-8",
        Some("js") => "text/javascript; charset=utf-8",
        Some("css") => "text/css; charset=utf-8",
        Some("json") => "application/json",
        Some("svg") => "image/svg+xml",
        _ => "application/octet-stream",
    }
}

pub fn serve(url: &str, web_dir: Option<&Path>) -> Response<Cursor<Vec<u8>>> {
    let path = if url == "/" { "/index.html" } else { url };
    let body: Option<Vec<u8>> = match web_dir {
        Some(dir) if !path.contains("..") && !path.contains('\\') => std::fs::read(dir.join(path.trim_start_matches('/'))).ok(),
        Some(_) => None,
        None => FILES.iter().find(|(p, _)| *p == path).map(|(_, b)| b.to_vec()),
    };
    match body {
        Some(b) => Response::from_data(b)
            .with_header(Header::from_bytes("Content-Type", mime(path)).unwrap())
            .with_header(Header::from_bytes("X-Content-Type-Options", "nosniff").unwrap()),
        None => Response::from_data(b"Not found".to_vec()).with_status_code(404),
    }
}
