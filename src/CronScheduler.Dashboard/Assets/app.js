(function () {
  'use strict';

  const THEME_KEY = 'cronscheduler-theme';
  const main = document.getElementById('main');
  const openRuns = new Set();
  let config = null;
  let view = null;
  let timer = null;
  let expired = false;

  // theme: follows prefers-color-scheme until the user toggles it.
  function storedTheme() {
    try { return localStorage.getItem(THEME_KEY); } catch { return null; }
  }

  if (storedTheme()) { document.documentElement.dataset.theme = storedTheme(); }

  document.getElementById('theme').addEventListener('click', () => {
    const current = document.documentElement.dataset.theme
      || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    const next = current === 'dark' ? 'light' : 'dark';
    document.documentElement.dataset.theme = next;
    try { localStorage.setItem(THEME_KEY, next); } catch { /* storage is blocked */ }
  });

  // every value from the server is added as a text node or a property, never as markup.
  function el(tag, props, ...children) {
    const node = document.createElement(tag);
    for (const [key, value] of Object.entries(props || {})) {
      if (key.startsWith('on')) { node.addEventListener(key.slice(2), value); }
      else if (key === 'key') { node.dataset.key = value; }
      else { node[key] = value; }
    }
    node.append(...children.filter((c) => c !== null && c !== undefined && c !== false));
    return node;
  }

  function replace(container, ...children) {
    const key = document.activeElement && document.activeElement.dataset.key;
    container.replaceChildren(...children.filter(Boolean));
    if (key) {
      const again = Array.from(container.querySelectorAll('[data-key]')).find((n) => n.dataset.key === key);
      if (again) { again.focus(); }
    }
  }

  function toast(message, isError) {
    // the expired-session toast replaces every later report.
    if (expired) { return; }
    const item = el('p', { className: isError ? 'error' : 'ok' }, message);
    document.getElementById('toast').append(item);
    setTimeout(() => item.remove(), 6000);
  }

  // shown once, however many requests of a refresh answer 401; auto-refresh stays off until the reload.
  function sessionExpired() {
    if (expired) { return; }
    expired = true;
    clearTimeout(timer);
    const reload = el('a', { href: location.href, onclick: (event) => { event.preventDefault(); location.reload(); } }, 'Reload');
    document.getElementById('toast').replaceChildren(
      el('p', { className: 'error' }, 'Your session has expired \u2014 sign in again. ', reload));
  }

  async function api(path, method, body) {
    const headers = { Accept: 'application/json', 'X-Requested-With': 'XMLHttpRequest' };
    if (method && method !== 'GET') { headers['X-CronScheduler-Dashboard'] = '1'; }
    if (body) { headers['Content-Type'] = 'application/json'; }
    const response = await fetch(new URL('api/' + path, document.baseURI), {
      method: method || 'GET', headers, body: body ? JSON.stringify(body) : undefined, credentials: 'same-origin'
    });
    if (response.status === 401) { sessionExpired(); }
    const type = response.headers.get('content-type') || '';
    const data = type.includes('json') ? await response.json() : null;
    if (!response.ok || response.redirected) {
      const error = new Error((data && (data.error || data.detail)) || 'Request failed (' + response.status + ').');
      error.status = response.status;
      throw error;
    }
    return data;
  }

  // the name goes in the query: a path segment cannot hold "." or "..".
  const jobPath = (name, action) => 'job' + (action ? '/' + action : '') + '?name=' + encodeURIComponent(name);
  // a path that starts with "//" would be read as scheme-relative.
  const link = (hash) => location.pathname.replace(/^\/+/, '/') + location.search + hash;
  const date = (value) => (value ? new Date(value).toLocaleString() : '-');
  const yesNo = (value) => (value ? 'Yes' : 'No');

  function relative(value) {
    if (!value) { return '-'; }
    const seconds = Math.round((new Date(value) - Date.now()) / 1000);
    const abs = Math.abs(seconds);
    const units = [[86400, 'd'], [3600, 'h'], [60, 'm'], [1, 's']];
    const [size, unit] = units.find(([s]) => abs >= s) || units[3];
    const text = Math.floor(abs / size) + unit;
    return seconds > 0 ? 'in ' + text : text + ' ago';
  }

  // a TimeSpan arrives as "[d.]hh:mm:ss[.fffffff]".
  function duration(value) {
    const parts = /^(?:(\d+)\.)?(\d+):(\d+):(\d+(?:\.\d+)?)$/.exec(value || '');
    if (!parts) { return value || '-'; }
    const [, days, hours, minutes, seconds] = parts;
    const total = (Number(days || 0) * 24 + Number(hours)) * 3600 + Number(minutes) * 60 + Number(seconds);
    if (Math.round(total * 1000) < 1) { return '<1 ms'; }
    if (Math.round(total * 1000) < 1000) { return Math.round(total * 1000) + ' ms'; }
    if (Math.round(total * 10) < 600) { return Math.round(total * 10) / 10 + ' s'; }
    const whole = Math.round(total);
    if (whole < 3600) { return Math.floor(whole / 60) + ' min ' + (whole % 60) + ' s'; }
    const inMinutes = Math.round(total / 60);
    return Math.floor(inMinutes / 60) + ' h ' + (inMinutes % 60) + ' min';
  }

  // "Some.Namespace.Job" is shown as "Job"; the full name is in the tooltip.
  const shortName = (type) => el('span', { title: type }, type.split('[')[0].split('.').pop());

  // a zone id may break after each "/".
  const zoneNodes = (zone) => (zone || '').split('/').flatMap((part, i, all) => (i < all.length - 1 ? [part + '/', el('wbr')] : [part]));

  const stateOf = (job) => (job.isRunning ? 'running' : job.isPaused ? 'paused' : job.consecutiveFailures > 0 ? 'failing' : 'idle');
  const badge = (text, css) => el('span', { className: 'badge ' + css }, text);

  function actions(job) {
    if (config.readOnly) { return null; }
    const run = async (verb, button) => {
      // not disabled: that would drop the keyboard focus.
      if (button.ariaBusy) { return; }
      button.ariaBusy = 'true';
      try {
        const result = await api(jobPath(job.name, verb), 'POST');
        if (verb === 'trigger' && !result.accepted) { toast(job.name + ' was not started; it may already be running.', true); }
        else { toast(job.name + ': ' + verb + ' accepted.'); }
      } catch (error) {
        toast(job.name + ': ' + error.message, true);
      }
      button.ariaBusy = null;
      refresh();
    };
    // pause and resume share a key, so focus stays on the button that replaces the other.
    const button = (verb, label) => el('button', {
      type: 'button', key: (verb === 'trigger' ? verb : 'toggle') + ':' + job.name, ariaLabel: label + ' ' + job.name,
      onclick: (event) => run(verb, event.currentTarget)
    }, label);
    return el('div', { className: 'actions' }, button('trigger', 'Trigger'),
      job.isPaused ? button('resume', 'Resume') : button('pause', 'Pause'));
  }

  function table(headings, rows, empty) {
    // the narrow layout turns each row into a card and shows the heading next to each value.
    rows.forEach((r) => Array.from(r.children).forEach((cell, i) => { cell.dataset.label = headings[i]; }));
    return el('table', null,
      el('thead', null, el('tr', null, ...headings.map((h) => el('th', { scope: 'col' }, h)))),
      el('tbody', null, ...(rows.length ? rows : [el('tr', null, el('td', { colSpan: headings.length, className: 'muted' }, empty))])));
  }

  const row = (...cells) => el('tr', null, ...cells.map((c) => el('td', null, ...[].concat(c))));

  function listView() {
    let jobs = [];
    let startup = [];
    const body = el('div');
    const startupBody = el('div');
    const search = el('input', { type: 'search', id: 'search', oninput: () => draw() });
    const filter = el('select', { id: 'filter', onchange: () => draw() },
      ...['all', 'running', 'paused', 'failing'].map((v) => el('option', { value: v }, v[0].toUpperCase() + v.slice(1))));
    const matches = {
      all: () => true, running: (j) => j.isRunning, paused: (j) => j.isPaused, failing: (j) => j.consecutiveFailures > 0
    };

    function draw() {
      const term = search.value.trim().toLowerCase();
      const rows = jobs.filter((j) => j.name.toLowerCase().includes(term) && matches[filter.value](j)).map((job) => row(
        el('a', { href: link('#/jobs/' + encodeURIComponent(job.name)), key: 'job:' + job.name }, job.name),
        [el('code', null, job.cronSchedule), el('div', { className: 'muted' }, ...zoneNodes(job.cronTimeZone))],
        badge(stateOf(job), stateOf(job)),
        job.lastRun
          ? [el('span', { className: job.lastRun.status }, job.lastRun.status), el('div', { className: 'muted', title: date(job.lastRunTime) }, relative(job.lastRunTime))]
          : '-',
        // a paused job keeps its old next run time, which would read as overdue.
        job.isPaused ? '-' : [relative(job.nextRunTime), el('div', { className: 'muted' }, date(job.nextRunTime))],
        job.overlapPolicy,
        actions(job) || ''
      ));
      replace(body, table(['Name', 'Schedule', 'State', 'Last run', 'Next run', 'Overlap', config.readOnly ? '' : 'Actions'], rows, 'No jobs match.'));
      replace(startupBody, table(['Job', 'Status', 'Started', 'Duration', 'Error'], startup.map((s) => row(
        shortName(s.jobType), el('span', { className: s.status }, s.status), date(s.startTime), duration(s.duration),
        s.errorMessage ? (s.errorType || '') + ': ' + s.errorMessage : '-'
      )), 'No startup jobs have run.'));
    }

    main.replaceChildren(
      el('section', null, el('h2', null, 'Jobs'),
        el('div', { className: 'toolbar' }, el('label', null, 'Search by name', search), el('label', null, 'State', filter)), body),
      el('section', null, el('h2', null, 'Startup jobs'), startupBody));

    return {
      async load() {
        [jobs, startup] = await Promise.all([api('jobs'), api('startup-jobs')]);
        draw();
      }
    };
  }

  function scheduleEditor(name) {
    // disabled until the job has loaded, so nothing is previewed or saved without its time zone.
    const cron = el('input', { type: 'text', id: 'cron', spellcheck: false, disabled: true });
    const zone = el('input', { type: 'text', id: 'zone', spellcheck: false, disabled: true });
    const save = el('button', { type: 'submit', disabled: true }, 'Save schedule');
    const preview = el('div', { ariaLive: 'polite' });
    let debounce = null;
    let sequence = 0;
    let dirty = false;
    let currentZone = null;

    const input = () => ({ cronSchedule: cron.value.trim(), cronTimeZone: zone.value.trim() || null });

    async function validate(current) {
      try {
        // Save keeps the job's zone when the field is empty, so preview in that zone.
        const value = input();
        const result = await api('schedule/validate', 'POST', { ...value, cronTimeZone: value.cronTimeZone || currentZone });
        if (current !== sequence) { return; }
        save.disabled = !result.succeeded;
        preview.replaceChildren(result.succeeded
          ? el('ul', null, ...result.nextOccurrences.map((o) => el('li', null, date(o))))
          : el('p', { className: 'error' }, result.error));
      } catch (error) {
        if (current !== sequence) { return; }
        // the session message already says what happened on a 401.
        preview.replaceChildren(...(error.status === 401 ? [] : [el('p', { className: 'error' }, error.message)]));
      }
    }

    function changed() {
      dirty = true;
      save.disabled = true;
      clearTimeout(debounce);
      const current = ++sequence;
      debounce = setTimeout(() => validate(current), 400);
    }

    cron.addEventListener('input', changed);
    zone.addEventListener('input', changed);

    async function submit(event) {
      event.preventDefault();
      if (!currentZone) { return; }
      const value = input();
      const zoneName = value.cronTimeZone || currentZone;
      if (!confirm('Change the schedule of ' + name + ' to "' + value.cronSchedule + '" in time zone ' + zoneName + '? The change lasts until restart unless a persistent options store is configured.')) { return; }
      save.disabled = true;
      try {
        await api(jobPath(name, 'schedule'), 'PUT', value);
        dirty = false;
        preview.replaceChildren();
        toast('Schedule saved.');
        refresh();
      } catch (error) {
        save.disabled = false;
        toast('Schedule not saved: ' + error.message, true);
      }
    }

    return {
      node: el('section', null, el('h2', null, 'Edit schedule'),
        el('form', { className: 'editor', onsubmit: submit },
          el('label', null, 'Cron expression', cron), el('label', null, 'Time zone', zone), save),
        preview),
      update(job) {
        currentZone = job.cronTimeZone;
        zone.placeholder = 'keep current (' + currentZone + ')';
        cron.disabled = false;
        zone.disabled = false;
        if (!dirty) {
          cron.value = job.cronSchedule;
          // empty keeps the current zone.
          zone.value = '';
        }
      }
    };
  }

  function detailView(name) {
    const head = el('section');
    const next = el('section');
    const runs = el('section');
    const editor = config.allowScheduleEdits && !config.readOnly ? scheduleEditor(name) : null;
    main.replaceChildren(el('p', null, el('a', { href: link('#/') }, 'Back to jobs')), head, ...(editor ? [editor.node] : []), next, runs);

    function runRow(run) {
      let detail = '-';
      if (run.errorMessage || run.errorDetail) {
        const box = el('details', { open: openRuns.has(run.runId) },
          el('summary', { key: 'run:' + run.runId, className: 'error' }, (run.errorType ? run.errorType + ': ' : '') + (run.errorMessage || 'Error')),
          el('pre', null, run.errorDetail || run.errorMessage),
          run.errorDetail && config.captureExceptionDetails
            && el('p', { className: 'muted' }, 'Details are captured because SchedulerMonitorOptions.CaptureExceptionDetails is on.'));
        box.addEventListener('toggle', () => { if (box.open) { openRuns.add(run.runId); } else { openRuns.delete(run.runId); } });
        detail = box;
      }
      return row(el('span', { className: run.status }, run.status), run.trigger, date(run.startTime), duration(run.duration), detail);
    }

    return {
      async load() {
        const [job, occurrences, history] = await Promise.all(
          [api(jobPath(name)), api(jobPath(name, 'occurrences') + '&count=5'), api(jobPath(name, 'runs'))]);
        const last = job.lastRun;
        const fields = [
          ['State', badge(stateOf(job), stateOf(job))], ['Job type', shortName(job.jobType)], ['Cron schedule', job.cronSchedule],
          ['Time zone', zoneNodes(job.cronTimeZone)], ['Overlap policy', job.overlapPolicy], ['Run immediately', yesNo(job.runImmediately)],
          ['Scope per run', yesNo(job.useScopePerRun)], ['Paused', yesNo(job.isPaused)], ['Running', yesNo(job.isRunning)],
          ['Active runs', String(job.activeRunCount)], ['Pending run', yesNo(job.hasPendingRun)], ['Last run time', date(job.lastRunTime)],
          ['Next run time', job.isPaused ? '-' : date(job.nextRunTime)], ['Last run', last ? last.status + ' (' + last.trigger + ')' : '-'],
          ['Consecutive failures', String(job.consecutiveFailures)], ['Total runs', String(job.totalRuns)],
          ['Total failures', String(job.totalFailures)], ['Schedule overridden', yesNo(job.scheduleOverridden)]
        ];
        replace(head, el('h2', null, job.name), actions(job), el('dl', null, ...fields.flatMap(([k, v]) => [el('dt', null, k), el('dd', null, ...[].concat(v))])));
        replace(next, el('h2', null, 'Next occurrences'), el('ul', null, ...occurrences.map((o) => el('li', null, date(o) + ' (' + relative(o) + ')'))));
        replace(runs, el('h2', null, 'Recent runs'), table(['Status', 'Trigger', 'Start', 'Duration', 'Error'], history.map(runRow), 'No runs yet.'));
        if (editor) { editor.update(job); }
      }
    };
  }

  let lastError = null;

  async function refresh() {
    clearTimeout(timer);
    if (!view || document.hidden || expired) { return; }
    const current = view;
    try {
      await current.load();
      lastError = null;
    } catch (error) {
      // report a repeating failure once.
      if (current === view && lastError !== error.message) {
        lastError = error.message;
        toast(error.status === 404 ? 'This job no longer exists.' : error.message, true);
      }
    }
    if (current === view && !expired) {
      clearTimeout(timer);
      timer = setTimeout(refresh, config.refreshIntervalSeconds * 1000);
    }
  }

  function route() {
    const match = /^#\/jobs\/(.+)$/.exec(location.hash);
    let name = null;
    if (match) {
      try { name = decodeURIComponent(match[1]); } catch { name = match[1]; }
    }
    view = name === null ? listView() : detailView(name);
    refresh();
  }

  async function start() {
    try {
      config = await api('config');
    } catch (error) {
      main.replaceChildren(el('p', { className: 'error' }, error.message));
      return;
    }
    document.title = config.title;
    document.getElementById('title').textContent = config.title;
    const zoneName = Intl.DateTimeFormat().resolvedOptions().timeZone;
    document.getElementById('theme').before(el('span', { className: 'zone-note muted' }, 'Times in your local time zone (' + zoneName + ')'));
    document.getElementById('footer').textContent = 'CronScheduler.Dashboard ' + config.version.split('+')[0];
    addEventListener('hashchange', route);
    document.addEventListener('visibilitychange', () => { if (document.hidden) { clearTimeout(timer); } else { refresh(); } });
    route();
  }

  start();
})();
