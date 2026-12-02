//! `ccs_engine.dll` – C ABI used by the WPF app (desktop/Ccs.Engine/NativeMethods.cs).
//!
//! All strings are UTF-8, NUL-terminated. Every string returned by this library
//! must be released with `ccs_free`. Nothing panics across the boundary.
//!
//! ```c
//! void* ccs_open(const char* config_json, char** error_out);   // NULL on failure, *error_out = message
//! char* ccs_call(void* handle, const char* method, const char* args_json);
//!       // returns {"ok":true,"data":...} or {"ok":false,"error":{"kind":"..","message":".."}}
//! void  ccs_close(void* handle);
//! void  ccs_free(char* s);
//! char* ccs_version(void);
//! ```
//! `config_json` = {"root": "\\\\fileserver\\Projects", "definitionsDir": null}.
//! Methods and arguments are the same as the web API (`Service::call`).

use ccs_engine::{Service, ServiceConfig};
use serde_json::{json, Value};
use std::ffi::{c_char, c_void, CStr, CString};
use std::panic::{catch_unwind, AssertUnwindSafe};
use std::ptr;

fn to_c(s: String) -> *mut c_char {
    // interior NULs cannot occur in JSON output, but never panic on it
    CString::new(s.replace('\0', "")).map(CString::into_raw).unwrap_or(ptr::null_mut())
}

unsafe fn from_c<'a>(p: *const c_char) -> Option<&'a str> {
    if p.is_null() {
        None
    } else {
        // SAFETY: caller passes a valid NUL-terminated string (contract above)
        unsafe { CStr::from_ptr(p) }.to_str().ok()
    }
}

fn internal(msg: &str) -> String {
    json!({ "ok": false, "error": { "kind": "internal", "message": msg } }).to_string()
}

/// # Safety
/// `config_json` must be a valid NUL-terminated UTF-8 string; `error_out` may be NULL.
#[no_mangle]
pub unsafe extern "C" fn ccs_open(config_json: *const c_char, error_out: *mut *mut c_char) -> *mut c_void {
    let result = catch_unwind(AssertUnwindSafe(|| -> Result<Service, String> {
        let text = unsafe { from_c(config_json) }.ok_or("config_json is not valid UTF-8")?;
        let cfg: ServiceConfig = serde_json::from_str(text).map_err(|e| format!("Invalid configuration: {e}"))?;
        Service::open(&cfg).map_err(|e| e.message)
    }))
    .unwrap_or_else(|_| Err("Engine panicked while opening".into()));
    match result {
        Ok(svc) => Box::into_raw(Box::new(svc)).cast(),
        Err(msg) => {
            if !error_out.is_null() {
                // SAFETY: caller provided a writable pointer
                unsafe { *error_out = to_c(msg) };
            }
            ptr::null_mut()
        }
    }
}

/// # Safety
/// `handle` must come from `ccs_open` and not be closed; strings must be valid NUL-terminated UTF-8.
#[no_mangle]
pub unsafe extern "C" fn ccs_call(handle: *mut c_void, method: *const c_char, args_json: *const c_char) -> *mut c_char {
    if handle.is_null() {
        return to_c(internal("Engine handle is null"));
    }
    // SAFETY: handle was created by ccs_open as Box<Service>
    let svc: &Service = unsafe { &*handle.cast::<Service>() };
    let out = catch_unwind(AssertUnwindSafe(|| {
        let Some(method) = (unsafe { from_c(method) }) else { return internal("method is not valid UTF-8") };
        let args: Value = match unsafe { from_c(args_json) } {
            None | Some("") => Value::Array(vec![]),
            Some(t) => match serde_json::from_str(t) {
                Ok(v) => v,
                Err(e) => return json!({ "ok": false, "error": { "kind": "validation", "message": format!("Invalid JSON: {e}") } }).to_string(),
            },
        };
        svc.call_envelope(method, args).to_string()
    }))
    .unwrap_or_else(|_| internal("Engine panicked"));
    to_c(out)
}

/// # Safety
/// `handle` must come from `ccs_open`; it must not be used afterwards.
#[no_mangle]
pub unsafe extern "C" fn ccs_close(handle: *mut c_void) {
    if !handle.is_null() {
        // SAFETY: created by Box::into_raw in ccs_open
        drop(unsafe { Box::from_raw(handle.cast::<Service>()) });
    }
}

/// # Safety
/// `s` must be a string returned by this library, or NULL.
#[no_mangle]
pub unsafe extern "C" fn ccs_free(s: *mut c_char) {
    if !s.is_null() {
        // SAFETY: created by CString::into_raw in to_c
        drop(unsafe { CString::from_raw(s) });
    }
}

#[no_mangle]
pub extern "C" fn ccs_version() -> *mut c_char {
    to_c(env!("CARGO_PKG_VERSION").to_string())
}

#[cfg(test)]
mod tests {
    use super::*;

    unsafe fn take(p: *mut c_char) -> String {
        let s = unsafe { CStr::from_ptr(p) }.to_str().unwrap().to_string();
        unsafe { ccs_free(p) };
        s
    }

    #[test]
    fn round_trip_through_the_c_abi() {
        let dir = tempfile::tempdir().unwrap();
        let cfg = CString::new(json!({ "root": dir.path() }).to_string()).unwrap();
        unsafe {
            let mut err = ptr::null_mut();
            let h = ccs_open(cfg.as_ptr(), &mut err);
            assert!(!h.is_null());
            let m = CString::new("createRun").unwrap();
            let a = CString::new(r#"[{"location":"L","prj":"P","es":"E"}]"#).unwrap();
            let out: Value = serde_json::from_str(&take(ccs_call(h, m.as_ptr(), a.as_ptr()))).unwrap();
            assert_eq!(out["ok"], true);
            assert_eq!(out["data"]["pending"][0]["node"]["id"], "a1");

            let bad = CString::new("{not json").unwrap();
            let out: Value = serde_json::from_str(&take(ccs_call(h, m.as_ptr(), bad.as_ptr()))).unwrap();
            assert_eq!(out["error"]["kind"], "validation");
            ccs_close(h);

            let missing = CString::new(r#"{"root":"/definitely/not/here"}"#).unwrap();
            assert!(ccs_open(missing.as_ptr(), &mut err).is_null());
            assert!(take(err).contains("not found"));
            assert!(!take(ccs_version()).is_empty());
        }
    }
}
