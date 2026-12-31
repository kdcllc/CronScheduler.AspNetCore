'use strict';

// Runs the unchanged dashboard script in a vm context with the smallest DOM it needs.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = path.join(__dirname, '../../src/CronScheduler.Dashboard/Assets/app.js');

class TextNode {
  constructor(text) { this.text = text; this.parent = null; }
  get textContent() { return this.text; }
}

class Element {
  constructor(tag) {
    this.tagName = tag;
    this.childNodes = [];
    this.parent = null;
    this.dataset = {};
    this.listeners = {};
  }

  get children() { return this.childNodes.filter((n) => n instanceof Element); }
  get textContent() { return this.childNodes.map((n) => n.textContent).join(''); }
  set textContent(value) { this.childNodes = []; this.append(value); }

  // like a browser, a select without a choice has the value of its first option.
  get value() {
    if (this.chosen !== undefined) { return this.chosen; }
    return this.tagName === 'select' ? this.children[0].value : '';
  }

  set value(value) { this.chosen = value; }

  adopt(node) {
    const child = node instanceof Element || node instanceof TextNode ? node : new TextNode(String(node));
    child.parent = this;
    return child;
  }

  append(...nodes) { this.childNodes.push(...nodes.map((n) => this.adopt(n))); }
  replaceChildren(...nodes) { this.childNodes = []; this.append(...nodes); }
  before(node) { this.parent.childNodes.splice(this.parent.childNodes.indexOf(this), 0, this.parent.adopt(node)); }
  remove() { this.parent.childNodes.splice(this.parent.childNodes.indexOf(this), 1); }
  addEventListener(type, listener) { this.listeners[type] = listener; }
  focus() {}

  // every element below this one, in document order.
  all(tag) {
    return this.children.flatMap((c) => [c, ...c.all()]).filter((c) => !tag || c.tagName === tag);
  }

  querySelectorAll() { return this.all().filter((c) => c.dataset.key !== undefined); }
}

const settle = async () => {
  for (let i = 0; i < 5; i++) { await new Promise((resolve) => setImmediate(resolve)); }
};

const json = (body, status = 200) => ({ body, status });

const CONFIG = { title: 'Jobs', version: '5.2.0', readOnly: false, allowScheduleEdits: true, refreshIntervalSeconds: 30 };

const JOB = {
  name: 'probe', jobType: 'Some.Namespace.ProbeJob', cronSchedule: '0 0 * * *', cronTimeZone: 'America/New_York',
  overlapPolicy: 'Skip', runImmediately: false, useScopePerRun: false, isPaused: false, isRunning: false,
  activeRunCount: 0, hasPendingRun: false, lastRunTime: null, nextRunTime: null, lastRun: null,
  consecutiveFailures: 0, totalRuns: 0, totalFailures: 0, scheduleOverridden: false
};

// routes: "path" (without "api/" and the query) to a response or a function that returns one.
async function load({ hash = '', pathname = '/cron/', search = '', routes = {} } = {}) {
  const root = new Element('body');
  const ids = {};
  for (const id of ['title', 'theme', 'main', 'footer', 'toast']) {
    ids[id] = new Element('div');
    root.append(ids[id]);
  }

  const app = {
    main: ids.main,
    toast: ids.toast,
    confirms: [],
    timers: new Map(),
    routes: {
      config: json(CONFIG), jobs: json([JOB]), 'startup-jobs': json([]), job: json(JOB),
      'job/occurrences': json([]), 'job/runs': json([]), ...routes
    },
    // runs the pending timers that have this delay.
    async fire(delay) {
      for (const [id, timer] of [...app.timers]) {
        if (timer.delay === delay) {
          app.timers.delete(id);
          timer.callback();
        }
      }
      await settle();
    },
    pending: (delay) => [...app.timers.values()].filter((t) => t.delay === delay).length
  };

  let nextTimer = 0;
  const context = vm.createContext({
    URL,
    document: {
      baseURI: 'http://localhost/cron/',
      documentElement: new Element('html'),
      activeElement: null,
      hidden: false,
      createElement: (tag) => new Element(tag),
      getElementById: (id) => ids[id],
      addEventListener() {}
    },
    window: {},
    location: { pathname, search, hash, href: 'http://localhost' + pathname + search + hash, reload() {} },
    localStorage: { getItem: () => null, setItem() {} },
    Intl: { DateTimeFormat: () => ({ resolvedOptions: () => ({ timeZone: 'UTC' }) }) },
    matchMedia: () => ({ matches: false }),
    addEventListener() {},
    confirm: (message) => { app.confirms.push(message); return false; },
    setTimeout: (callback, delay) => { app.timers.set(++nextTimer, { callback, delay }); return nextTimer; },
    clearTimeout: (id) => { app.timers.delete(id); },
    fetch: async (url) => {
      const route = app.routes[url.pathname.replace('/cron/api/', '')];
      const { body, status } = typeof route === 'function' ? route() : route;
      return {
        status, ok: status >= 200 && status < 300, redirected: false,
        headers: { get: () => (body === null ? null : 'application/json') },
        json: async () => body
      };
    }
  });

  vm.runInContext(fs.readFileSync(SCRIPT, 'utf8'), context, { filename: SCRIPT });
  await settle();
  return app;
}

module.exports = { JOB, TextNode, json, load, settle };
