// CCS web UI. Plain ES module, no build step, served by ccs-server.exe.
// Every call goes to POST /api/<method> with a JSON array of arguments – the
// same methods the WPF app calls through ccs_engine.dll (Service::call).

/* global mermaid */

const api = {
  async call(method, ...args) {
    const res = await fetch(`/api/${method}`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(args),
    });
    const env = await res.json().catch(() => ({ ok: false, error: { message: res.statusText } }));
    if (!env.ok) {
      const err = new Error(env.error?.message ?? 'Request failed');
      err.kind = env.error?.kind;
      throw err;
    }
    return env.data;
  },
};

const h = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
const nl = (s) => h(s).replace(/\n/g, '<br>');
const fmt = (iso) => (iso ? new Date(iso).toLocaleString() : '');
const PHASE = { p1: '1. Intake', p2: '2. Estimating', p3: '3. Production', p4: '4. Release', done: 'Finished' };

const root = document.getElementById('app');
let config = null;
let process = null;
let view = viewFromHash();
let message = null;
let user = localStorage.getItem('ccs.user') ?? '';

mermaid.initialize({ startOnLoad: false, securityLevel: 'strict', flowchart: { htmlLabels: true } });

// Renders can overlap (fast clicks). Only the latest may touch the DOM.
let generation = 0;
class Stale extends Error {}
const live = (gen) => { if (gen !== generation) throw new Stale(); };

// Deep links: #/run/<id> opens a phase (used by CCS Model "Open in web"), #/process, #/registry.
function viewFromHash() {
  const m = location.hash.match(/^#\/(run)\/([\w-]+)$|^#\/(process|registry)$/);
  if (m?.[1]) return { name: 'run', id: m[2] };
  if (m?.[3]) return { name: m[3] };
  return { name: 'list' };
}
const hashOf = (v) => (v.name === 'run' ? `#/run/${v.id}` : v.name === 'list' ? '#/' : `#/${v.name}`);

async function go(next) {
  view = next;
  message = null;
  if (location.hash !== hashOf(next)) history.pushState(null, '', hashOf(next));
  await render();
}

window.addEventListener('popstate', () => { view = viewFromHash(); message = null; render(); });

/** Link that opens the phase in the CCS Model desktop app (registered URL scheme ccs-model:). */
const modelLink = (run) => `ccs-model://open?run=${encodeURIComponent(run.id)}&folder=${encodeURIComponent(run.folder ?? '')}`;

async function render() {
  const gen = ++generation;
  try {
    await renderInto(gen);
  } catch (e) {
    if (!(e instanceof Stale)) throw e;
  }
}

async function renderInto(gen) {
  try {
    config ??= await api.call('getConfig');
    process ??= await api.call('getProcess');
  } catch (e) {
    root.innerHTML = `<div class="ccs-msg error">${h(e.message)}</div>`;
    return;
  }
  live(gen);
  const tab = (name, text) => `<button data-nav="${name}" class="${view.name === name || (name === 'list' && view.name === 'run') ? 'on' : ''}">${text}</button>`;
  root.innerHTML = `
    <header class="ccs-bar">
      <strong>CCS – Project Life Cycle</strong>
      <nav>${tab('list', 'Phases')}${tab('process', 'Process')}${tab('registry', 'Released IDs')}</nav>
      <span class="small root" title="Project share">${h(config.root)}</span>
      <input class="user" data-user placeholder="Your name" value="${h(user)}" title="Recorded in the step history">
    </header>
    ${message ? `<div class="ccs-msg ${message.kind}">${h(message.text)}${message.reload ? ' <button data-reload>Reload</button>' : ''}</div>` : ''}
    <main class="ccs-main"></main>`;
  root.querySelectorAll('[data-nav]').forEach((b) => (b.onclick = () => go({ name: b.dataset.nav })));
  root.querySelector('[data-user]').onchange = (e) => { user = e.target.value.trim(); localStorage.setItem('ccs.user', user); };
  const reload = root.querySelector('[data-reload]');
  if (reload) reload.onclick = () => go(view);
  const main = root.querySelector('.ccs-main');
  try {
    if (view.name === 'list') await renderList(main, gen);
    else if (view.name === 'run') await renderRun(main, view.id, gen);
    else if (view.name === 'process') await renderProcess(main, gen);
    else if (view.name === 'registry') await renderRegistry(main, gen);
  } catch (e) {
    if (e instanceof Stale) throw e;
    main.innerHTML = `<div class="ccs-msg error">${h(e.message)}</div>`;
  }
}

async function renderList(main, gen) {
  const runs = await api.call('listRuns');
  live(gen);
  main.innerHTML = `
    <section class="card">
      <h2>New phase</h2>
      <p class="small muted">Creates <code>${h(config.layout.projectFolder)}/${h(config.layout.phaseFolder)}</code> with the standard sub-folders on the project share.</p>
      <form class="grid" data-create>
        <label>Project location<input name="location" required></label>
        <label>Project code PRJ-# (may be blank)<input name="prj" placeholder="PRJ-"></label>
        <label>Phase code ES-#<input name="es" required placeholder="ES-"></label>
        <label class="wide">Scope (optional)<textarea name="scope" rows="2"></textarea></label>
        <div><button class="primary">Create</button></div>
      </form>
    </section>
    <section class="card">
      <h2>Phases</h2>
      ${runs.length ? `<table><thead><tr><th>ES-#</th><th>PRJ-#</th><th>Location</th><th>Status</th><th>Current step</th><th>Folder</th><th>Updated</th><th></th></tr></thead><tbody>
      ${runs.map((r) => `<tr>
        <td><strong>${h(r.es)}</strong></td><td>${h(r.prj || '—')}</td><td>${h(r.location)}</td>
        <td><span class="pill ${h(r.phase)}">${h(PHASE[r.phase] ?? r.phase)}</span>${r.quantityTBD ? ' <span class="pill warn">Qty TBD</span>' : ''}</td>
        <td class="small">${r.active.map((a) => `${a.track !== 'main' ? `<span class="pill ext">${h(a.track)}</span> ` : ''}${h(a.label)}`).join('<br>')}</td>
        <td class="small"><code>${h(r.folder)}</code></td>
        <td class="small">${h(fmt(r.updatedAt))}</td>
        <td><button data-open="${h(r.id)}">Open</button></td></tr>`).join('')}
      </tbody></table>` : '<p class="muted">No phases yet.</p>'}
    </section>`;
  main.querySelector('[data-create]').onsubmit = async (ev) => {
    ev.preventDefault();
    try {
      const { run } = await api.call('createRun', Object.fromEntries(new FormData(ev.target)));
      await go({ name: 'run', id: run.id });
    } catch (e) {
      message = { kind: 'error', text: e.message };
      await render();
    }
  };
  main.querySelectorAll('[data-open]').forEach((b) => (b.onclick = () => go({ name: 'run', id: b.dataset.open })));
}

async function renderRun(main, id, gen) {
  const { run, pending } = await api.call('getRun', id);
  live(gen);
  const f = run.fields;
  const nodeLabel = (diagramId, nodeId) => process.diagrams.find((d) => d.id === diagramId)?.nodes.find((n) => n.id === nodeId)?.label.replace(/\n/g, ' ') ?? nodeId;
  main.innerHTML = `
    <button data-back class="link">← Phases</button>
    <section class="card head">
      <h2>${h(run.es)} ${run.prj ? `· ${h(run.prj)}` : ''} <span class="pill ${run.status === 'completed' ? 'done' : 'p1'}">${h(run.status)}</span></h2>
      <div class="muted">${h(run.location)}${run.scope ? ` — ${nl(run.scope)}` : ''}</div>
      <div class="kv">
        <span>Folder: <code class="copy" data-copy="${h(config.root)}/${h(run.folder)}" title="Click to copy the full path">${h(run.folder)}</code></span>
        <span><a class="button" href="${h(modelLink(run))}" title="Opens this phase in the CCS Model desktop app (must be installed on this PC)">Open model in CCS Model</a></span>
        <span>Quantity: <b>${f.quantity ?? '—'}${f.quantityTBD ? ' (TBD)' : ''}</b></span>
        <span>GP: <b>${f.gp != null ? `${h(f.gp)}%` : '—'}</b></span>
        <span>WPS: <b>${f.wps?.length ? h(f.wps.join(', ')) : '—'}</b></span>
      </div>
    </section>
    <section class="card">
      <h2>PDF drawing inspection</h2>
      <form data-pdf-review>
        <label>Drawing PDF<input type="file" accept=".pdf,application/pdf" required></label>
        <button>Inspect with PdfCraft</button>
      </form>
      <p data-pdf-status role="status" class="small"></p>
      <pre data-pdf-result hidden></pre>
    </section>
    <div class="cols">
      <section class="card steps">
        <h2>To do</h2>
        ${pending.length ? pending.map((p) => stepForm(p, run)).join('') : '<p class="muted">No open steps.</p>'}
        ${run.handoffs.length ? `<h3>Hand-offs to other teams</h3><ul class="small">${run.handoffs.map((x) => `<li>${h(fmt(x.at))} — ${h(x.label.replace(/\n/g, ' '))}</li>`).join('')}</ul>` : ''}
        <h3>History</h3>
        <ol class="history small">${run.history.filter((x) => !x.auto).slice().reverse().map((x) => `<li>
          <span class="muted">${h(fmt(x.at))}${x.user ? ` · ${h(x.user)}` : ''}</span> ${x.track !== 'main' ? `<span class="pill ext">${h(x.track)}</span>` : ''}
          ${h(nodeLabel(x.diagram, x.node))}${x.choice ? ` → <b>${h(x.choice)}</b>` : ''}
          ${summarise(x.data)}</li>`).join('')}</ol>
      </section>
      <section class="card diagrams">
        <p class="small muted">Red border = current step · green = done · dashed = waiting</p>
        <div class="mmd" data-diagram-track="main"></div>
        ${run.tracks.filter((x) => x.id !== 'main').map((x) => `<h3>Parallel track ${h(x.id)} <span class="pill">${h(x.status)}</span></h3><div class="mmd" data-diagram-track="${h(x.id)}"></div>`).join('')}
      </section>
    </div>`;
  bindPdfReview(main, gen);
  main.querySelector('[data-back]').onclick = () => go({ name: 'list' });
  main.querySelectorAll('[data-copy]').forEach((el) => (el.onclick = () => navigator.clipboard?.writeText(el.dataset.copy.replace(/\//g, config.root.includes('\\') ? '\\' : '/'))));

  main.querySelectorAll('form[data-step]').forEach((form) => {
    form.onsubmit = async (ev) => {
      ev.preventDefault();
      const data = {};
      for (const el of form.elements) {
        if (el.name && el.name !== '_choice') data[el.name] = el.type === 'checkbox' ? el.checked : el.value;
      }
      try {
        await api.call('completeStep', id, {
          track: form.dataset.track,
          node: form.dataset.step,
          choice: ev.submitter?.value || undefined,
          data,
          rev: run.rev,
          user: user || undefined,
        });
        message = null;
      } catch (e) {
        message = { kind: 'error', text: e.message, reload: e.kind === 'conflict' };
      }
      await render();
    };
  });

  for (const el of main.querySelectorAll('[data-diagram-track]')) {
    await drawMermaid(el, await api.call('runDiagram', id, el.dataset.diagramTrack), gen);
  }
}

function bindPdfReview(main, gen) {
  const form = main.querySelector('[data-pdf-review]');
  const status = main.querySelector('[data-pdf-status]');
  const report = main.querySelector('[data-pdf-result]');
  const button = form.querySelector('button');
  form.onsubmit = async (event) => {
    event.preventDefault();
    const file = form.querySelector('input').files[0];
    if (!file) return;
    report.hidden = true;
    report.textContent = '';
    if (file.size > 16 * 1024 * 1024) {
      status.textContent = 'Choose a PDF of 16 MiB or less.';
      return;
    }
    button.disabled = true;
    status.textContent = 'Inspecting drawing…';
    try {
      const response = await fetch('/api/inspectPdf', {
        method: 'POST',
        headers: { 'Content-Type': 'application/vnd.ccs.pdf-review' },
        body: file,
      });
      const result = await response.json();
      live(gen);
      if (!result.ok) throw new Error(result.error?.message ?? 'PDF inspection failed');
      status.textContent = file.name;
      report.textContent = JSON.stringify(result.data, null, 2);
      report.hidden = false;
    } catch (error) {
      if (!(error instanceof Stale)) status.textContent = error.message;
    } finally {
      button.disabled = false;
    }
  };
}

function stepForm(p, run) {
  const n = p.node;
  const prefill = (fd) => (fd.from ? fd.from.split('.').reduce((o, k) => o?.[k], run) : undefined);
  const fields = p.fields.map((fd) => fieldHtml(fd, prefill(fd))).join('');
  const ev = p.evidence
    ? `<div class="evidence small ${p.evidence.count ? 'ok' : ''}" title="${h(p.evidence.path)}">📁 ${h(p.evidence.dir)} — ${p.evidence.count} file${p.evidence.count === 1 ? '' : 's'}${p.evidence.ext ? ` (${h(p.evidence.ext.join(', '))})` : ''}</div>`
    : '';
  if (p.actor === 'ai') {
    return `<div class="step ai">
      <div class="step-title"><span class="pill ai">${h(p.track)}</span> ${nl(n.label)}</div>
      <div class="small muted">AI is reviewing… ${p.track.startsWith('AI-') ? h(run.tracks.find((t) => t.id === p.track)?.context?.label ?? '') : ''}</div></div>`;
  }
  const gate = p.reviewsOpen?.length
    ? `<div class="gate small">AI review not finished: <b>${p.reviewsOpen.map(h).join('; ')}</b>. Finish it, or give a reason to go on without it.
       <label>Waiver reason<textarea name="reviewWaiver" rows="2"></textarea></label></div>`
    : '';
  const buttons = p.choices
    ? p.choices.map((c) => `<button name="_choice" value="${h(c)}" class="${c === 'Yes' ? 'primary' : ''}" ${p.ready ? '' : 'disabled'}>${h(c)}</button>`).join('')
    : `<button class="primary" ${p.ready ? '' : 'disabled'}>Done</button>`;
  return `<form class="step ${p.ready ? '' : 'waiting'}" data-step="${h(n.id)}" data-track="${h(p.track)}">
    <div class="step-title">${p.track !== 'main' ? `<span class="pill ext">${h(p.track)}</span> ` : ''}${nl(n.label)}</div>
    ${p.ready ? '' : '<div class="small muted">Waiting for parallel branches</div>'}
    ${ev}${gate}${fields}<div class="actions">${buttons}</div></form>`;
}

function fieldHtml(fd, value) {
  const l = h(fd.label);
  const req = fd.required ? 'required' : '';
  if (fd.type === 'check') return `<label class="check"><input type="checkbox" name="${h(fd.name)}" ${value ? 'checked' : ''}> ${l}</label>`;
  if (fd.type === 'textarea' || fd.type === 'list') {
    const v = Array.isArray(value) ? value.join('\n') : value ?? '';
    return `<label>${l}<textarea name="${h(fd.name)}" rows="${fd.type === 'list' ? 4 : 2}" ${req}>${h(v)}</textarea></label>`;
  }
  const type = fd.type === 'number' ? 'number' : 'text';
  return `<label>${l}<input type="${type}" name="${h(fd.name)}" value="${h(value ?? '')}" ${fd.min != null ? `min="${fd.min}"` : ''} step="any" ${req}></label>`;
}

function summarise(data) {
  if (!data) return '';
  const parts = Object.entries(data)
    .filter(([, v]) => v !== '' && v !== false && v != null && !(Array.isArray(v) && !v.length))
    .map(([k, v]) => `${h(k)}: ${h(v === true ? '✓' : Array.isArray(v) ? v.join(', ') : v)}`);
  return parts.length ? `<div class="muted">${parts.join(' · ')}</div>` : '';
}

let seq = 0;
async function drawMermaid(el, text, gen) {
  const { svg } = await mermaid.render(`ccs-mmd-${++seq}`, text);
  live(gen);
  el.innerHTML = svg;
}

async function renderProcess(main, gen) {
  main.innerHTML = process.diagrams.map((dg) => `<section class="card"><h2>${h(dg.title)}</h2><div class="mmd" data-dg="${h(dg.id)}"></div></section>`).join('');
  for (const el of main.querySelectorAll('[data-dg]')) await drawMermaid(el, await api.call('processDiagram', el.dataset.dg), gen);
}

async function renderRegistry(main, gen) {
  const rows = await api.call('getRegistry');
  live(gen);
  main.innerHTML = `<section class="card"><h2>Released IDs</h2>
    ${rows.length ? `<table><thead><tr><th>Project</th><th>ES-#</th><th>Kind</th><th>ID</th><th>Released</th></tr></thead><tbody>
    ${rows.map((r) => `<tr><td>${h(r.key)}</td><td>${h(r.es)}</td><td>${h(r.kind)}</td><td><b>${h(r.id)}</b></td><td class="small">${h(fmt(r.at))}</td></tr>`).join('')}</tbody></table>` : '<p class="muted">Nothing released yet.</p>'}
  </section>`;
}

render();
