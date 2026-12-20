const { readFileSync } = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const html = readFileSync(__dirname + '/lich-thang/dist/index.html', 'utf8');
const code = html.match(/<script>([\s\S]*?)<\/script>/)[1];
new vm.Script(code);
const start = code.indexOf('const get =');
const icsStart = code.indexOf('const escapeIcs');
const icsEnd = code.indexOf('get("export-event").onclick');
const timestampLine = code.match(/function timestamp\([^\n]*/)[0];
const scope = vm.createContext({TextEncoder});
vm.runInContext(code.slice(0,start) + timestampLine + code.slice(icsStart,icsEnd) +
  'globalThis.api = {lunarOf,dateOf,calendarFile};',scope);
const {lunarOf,dateOf,calendarFile} = scope.api;
for (const [solar,expected] of Object.entries({
  '1984-02-02':[1,1,1984,false], '1984-05-30':[1,5,1984,false],
  '2004-03-20':[30,2,2004,false], '2004-03-21':[1,2,2004,true], '2004-04-19':[1,3,2004,false],
  '2024-02-10':[1,1,2024,false], '2025-01-29':[1,1,2025,false],
  '2026-02-17':[1,1,2026,false], '2026-09-25':[15,8,2026,false], '2027-02-06':[1,1,2027,false],
})) {
  const { day, month, year, leap } = lunarOf(dateOf(solar));
  assert.deepEqual([day,month,year,leap],expected,solar);
}
let previous;
for (let ms=Date.UTC(1901,0,1); ms<Date.UTC(2100,0,1); ms+=86400000) {
  const lunar=lunarOf(new Date(ms));
  assert(lunar.day>=1 && lunar.day<=30 && lunar.month>=1 && lunar.month<=12, new Date(ms).toISOString());
  if (previous) assert(lunar.day===previous.day+1 || (lunar.day===1 && previous.day>=29), new Date(ms).toISOString());
  previous=lunar;
}
const exported=calendarFile({id:'test',date:'2026-12-01',time:'08:30',title:'Ngày hẹn, Việt Nam',body:'Một; dòng\n'+'Tiếng Việt '.repeat(30),reminder:'15'});
assert.match(exported,/DTSTART:20261201T013000Z/);
assert.match(exported,/TRIGGER:-PT15M/);
assert(exported.includes('SUMMARY:Ngày hẹn\\, Việt Nam'));
assert(exported.includes('DESCRIPTION:Một\\; dòng\\n'));
assert(exported.split('\r\n').every(line=>Buffer.byteLength(line)<=75));
const reminderCode = code.slice(code.indexOf('function checkReminders()'),code.indexOf('function renderAlerts()'));
const reminderScope = vm.createContext({});
vm.runInContext(`
  const dayMs = 86400000;
  ${timestampLine}
  const Date = {parse:globalThis.Date.parse, now:()=>globalThis.Date.parse("2026-11-30T09:45:00+07:00")};
  const sample = {kind:"event", date:"2026-11-30", time:"10:00", reminder:"15"};
  let entries = [
    {...sample,id:"due"}, {...sample,id:"off",reminder:""}, {...sample,id:"later",time:"10:01"},
    {...sample,id:"done",fired:true}, {...sample,id:"old",date:"2026-11-29",time:"09:44"},
    {...sample,id:"note",kind:"note"}
  ];
  let alerts = [];
  const loadEntries = () => entries;
  const persist = next => { entries = next; return true; };
  const todayKey = () => "2026-11-30";
  const lastToday = todayKey();
  const byTime = () => 0;
  const renderAlerts = () => {};
  ${reminderCode}
  checkReminders(); checkReminders();
  globalThis.results = {entries,alerts};
`,reminderScope);
assert.equal(reminderScope.results.alerts.length,1);
assert.equal(reminderScope.results.alerts[0].id,'due');
assert.equal(reminderScope.results.entries.filter(entry=>entry.fired).length,2);
console.log('Lunar fixtures, daily continuity through 1901–2099, .ics, and reminder checks passed.');
