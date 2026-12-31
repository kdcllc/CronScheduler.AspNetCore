'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { JOB, TextNode, json, load, settle } = require('./harness.js');

const detail = (options) => load({ hash: '#/jobs/probe', ...options });

// the <dd> that follows the <dt> with this heading.
function field(app, heading) {
  const list = app.main.all('dl')[0].children;
  return list[list.findIndex((n) => n.tagName === 'dt' && n.textContent === heading) + 1];
}

const shape = (node) => node.childNodes.map((n) => (n instanceof TextNode ? n.textContent : '<' + n.tagName + '>'));

test('R1: links from a "//" path start with exactly one slash', async () => {
  const list = await load({ pathname: '//cron/', search: '?a=1' });
  assert.equal(list.main.all('a')[0].href, '/cron/?a=1#/jobs/probe');

  const view = await detail({ pathname: '///cron/', search: '?a=1' });
  assert.equal(view.main.all('a')[0].href, '/cron/?a=1#/');
});

test('R2: durations', async () => {
  const cases = [
    ['00:00:00.0004000', '<1 ms'],
    ['00:00:00.0000000', '<1 ms'],
    ['00:00:00.0005000', '1 ms'],
    ['00:00:00.0040000', '4 ms'],
    ['00:00:01.2340000', '1.2 s'],
    ['00:02:05', '2 min 5 s'],
    ['1.02:03:00', '26 h 3 min'],
    ['soon', 'soon'],
    ['', '-']
  ];
  const startup = cases.map(([duration]) => ({ jobType: 'A.B', status: 'Succeeded', startTime: null, duration }));

  const app = await load({ routes: { 'startup-jobs': json(startup) } });

  const rows = app.main.all('tbody')[1].children;
  assert.deepEqual(rows.map((r, i) => [cases[i][0], r.children[3].textContent]), cases);
});

test('two concurrent 401 responses show one session message and stop auto-refresh', async () => {
  const app = await load();
  assert.equal(app.pending(30000), 1);

  let rejected = 0;
  const unauthorized = () => { rejected++; return json(null, 401); };
  app.routes.jobs = unauthorized;
  app.routes['startup-jobs'] = unauthorized;
  await app.fire(30000);

  assert.equal(rejected, 2);
  assert.equal(app.toast.children.length, 1);
  assert.match(app.toast.textContent, /^Your session has expired/);
  assert.equal(app.pending(30000), 0);
});

async function preview(app, expression) {
  const cron = app.main.all('input').find((n) => n.id === 'cron');
  cron.value = expression;
  cron.listeners.input();
  await app.fire(400);
  return app.main.all('div').find((n) => n.ariaLive === 'polite');
}

test('R3: the schedule preview is empty on a 401 and shows other errors', async () => {
  const app = await detail({ routes: { 'schedule/validate': json({ error: 'Bad expression.' }, 400) } });

  const area = await preview(app, 'x');
  assert.equal(area.textContent, 'Bad expression.');

  app.routes['schedule/validate'] = json(null, 401);
  await preview(app, 'y');

  assert.equal(area.childNodes.length, 0);
  assert.equal(app.toast.children.length, 1);
  assert.match(app.toast.textContent, /^Your session has expired/);
});

test('R4: the job list lets a time zone break after "/"', async () => {
  const app = await load();

  const cell = app.main.all('tbody')[0].children[0].children[1];
  assert.deepEqual(shape(cell.all('div')[0]), ['America/', '<wbr>', 'New_York']);
});

test('R4: the detail view lets a time zone break after "/"', async () => {
  const app = await detail();

  assert.deepEqual(shape(field(app, 'Time zone')), ['America/', '<wbr>', 'New_York']);
  const zone = app.main.all('input').find((n) => n.id === 'zone');
  assert.equal(zone.placeholder, 'keep current (America/New_York)');
});

test('R5: the detail job type is the short name with the full name as tooltip', async () => {
  const app = await detail();

  const [name, ...rest] = field(app, 'Job type').childNodes;
  assert.equal(rest.length, 0);
  assert.equal(name.tagName, 'span');
  assert.equal(name.textContent, 'ProbeJob');
  assert.equal(name.title, JOB.jobType);
});

test('R6: the schedule confirm text', async () => {
  const app = await detail();

  app.main.all('form')[0].listeners.submit({ preventDefault() {} });
  await settle();

  assert.deepEqual(app.confirms, [
    'Change the schedule of probe to "0 0 * * *" in time zone America/New_York? '
      + 'The change lasts until restart unless a persistent options store is configured.'
  ]);
});

test('a paused job shows "-" as its next run in the list and the detail', async () => {
  const nextRunTime = '2020-01-01T00:00:00Z';
  const render = async (isPaused) => {
    const job = { ...JOB, isPaused, nextRunTime };
    const list = await load({ routes: { jobs: json([job]) } });
    const view = await detail({ routes: { job: json(job) } });
    return [list.main.all('tbody')[0].children[0].children[4].textContent, field(view, 'Next run time').textContent];
  };

  const [listCell, detailCell] = await render(false);
  assert.match(listCell, /^\d+d ago/);
  assert.notEqual(detailCell, '-');

  assert.deepEqual(await render(true), ['-', '-']);
});
