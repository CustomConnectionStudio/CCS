use crate::{error_body, json_response};
use std::fs;
use std::io::{self, Read, Write};
use std::process::{Command, Stdio};
use std::sync::Mutex;
use std::time::{Duration, Instant};
use tiny_http::{Method, Request, Response};

const PDF_LIMIT: usize = 16 * 1024 * 1024;
const REPORT_LIMIT: usize = 128 * 1024;
static INSPECTION: Mutex<()> = Mutex::new(());

pub fn inspect(req: &mut Request) -> Response<io::Cursor<Vec<u8>>> {
    let failure = |status, kind, message| json_response(status, &error_body(kind, message));
    if *req.method() != Method::Post {
        return failure(405, "validation", "Use POST");
    }
    if !req.headers().iter().any(|header| {
        header.field.equiv("Content-Type")
            && header.value.as_str() == "application/vnd.ccs.pdf-review"
    }) {
        return failure(415, "validation", "Unsupported PDF review request");
    }
    let Some(length) = req.body_length().filter(|n| *n <= PDF_LIMIT) else {
        return failure(413, "validation", "PDF must be 16 MiB or smaller");
    };
    let Ok(_guard) = INSPECTION.try_lock() else {
        return failure(503, "busy", "Another PDF inspection is running");
    };
    let executable = match std::env::current_exe() {
        Ok(mut path) => {
            path.set_file_name(if cfg!(windows) { "pdfcraft-cli.exe" } else { "pdfcraft-cli" });
            path
        }
        Err(_) => return failure(503, "unavailable", "PdfCraft is unavailable"),
    };
    if !executable.is_file() {
        return failure(503, "unavailable", "Install PdfCraft beside ccs-server to enable PDF review");
    }

    let mut bytes = Vec::with_capacity(length);
    if req.as_reader().take(length as u64).read_to_end(&mut bytes).is_err()
        || bytes.len() != length
        || !bytes.starts_with(b"%PDF-")
    {
        return failure(400, "validation", "Select a valid PDF file");
    }
    match run(&executable, &bytes) {
        Ok(report) => json_response(200, &serde_json::json!({ "ok": true, "data": report })),
        Err(error) if error.kind() == io::ErrorKind::TimedOut => {
            failure(504, "timeout", "PdfCraft inspection timed out")
        }
        Err(error) if error.kind() == io::ErrorKind::InvalidData => {
            failure(422, "validation", "PdfCraft could not inspect this PDF")
        }
        Err(_) => failure(500, "io", "Could not run PdfCraft inspection"),
    }
}

fn run(executable: &std::path::Path, bytes: &[u8]) -> io::Result<serde_json::Value> {
    let scratch = tempfile::Builder::new().prefix("ccs-pdf-").tempdir()?;
    let input = scratch.path().join("drawing.pdf");
    fs::OpenOptions::new().create_new(true).write(true).open(&input)?.write_all(bytes)?;
    let mut process = Command::new(executable)
        .arg("info")
        .arg(&input)
        .current_dir(scratch.path())
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::null())
        .spawn()?;
    let pipe = process.stdout.take().expect("stdout was piped");
    let output = std::thread::spawn(move || {
        let mut report = Vec::new();
        pipe.take(REPORT_LIMIT as u64 + 1).read_to_end(&mut report)?;
        Ok::<_, io::Error>(report)
    });
    let deadline = Instant::now() + Duration::from_secs(30);
    let status = loop {
        match process.try_wait() {
            Ok(Some(status)) => break Ok(status),
            Ok(None) if Instant::now() < deadline => std::thread::sleep(Duration::from_millis(40)),
            result => {
                let _ = process.kill();
                let _ = process.wait();
                break Err(result.err().unwrap_or_else(|| io::Error::new(io::ErrorKind::TimedOut, "PDF inspection timed out")));
            }
        }
    };
    let report = output.join().map_err(|_| io::Error::other("PDF output reader failed"))??;
    if !status?.success() || report.len() > REPORT_LIMIT {
        return Err(io::Error::new(io::ErrorKind::InvalidData, "Invalid PDF inspection result"));
    }
    serde_json::from_slice(&report).map_err(|err| io::Error::new(io::ErrorKind::InvalidData, err))
}
