// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

// Plays the browser demo's own rules with made-up captains and records what
// happened, one game per line. The C# tests replay the same games and must end
// in the same state. Uses the JavaScript runner included with macOS:
//
//   /System/Library/Frameworks/JavaScriptCore.framework/Versions/Current/Helpers/jsc \
//     scripts/record-demo.js -- <games> <seed> > tests/Core.Tests/demo-games.jsonl

const html = readFile("docs/reference/first-light-browser-demo.html");
const core = html.slice(html.indexOf("<script>") + 8, html.indexOf("   INTERFACE")).replace(/\/\* =+\s*$/, "");

// JavaScript adds 0.1-sized steps inexactly, so Dravec's pressure can stop at
// 99.9999 and the Oath then arms one tick late. The C# core counts exactly;
// rounding here to tenths makes the demo do the same. Nothing else is changed.
const inexact = "st.dravec = clamp(st.dravec + inc);";
if (core.split(inexact).length !== 2) throw new Error("The demo's pressure rule has changed; check this script.");
const exact = core.replace(inexact, "st.dravec = Math.round(clamp(st.dravec + inc) * 10) / 10;");

const demo = new Function((arguments[2] === "unrounded" ? core : exact) + `
  return { apply, initialState, execOptions, approachAvailable,
           tables: { OFFICERS, CLUES, GLYPHS, SITES, PROPOSALS, APPROACH_MULT, ASKS } };`)();

const games = Number(arguments[0] || 150);
let seed = Number(arguments[1] || 1);
function random() { // mulberry32: the same seed always gives the same games
  seed = (seed + 0x6d2b79f5) | 0;
  let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
}
const pick = list => list[Math.floor(random() * list.length)];
const chance = p => random() < p;

const ORDERS = { signal: ["wake", "log"], vessel: ["hail", "shields"], sensors: ["longrange", "survey"] };
const MEANINGS = ["star", "share", "hidden", "city", "water", "night", ""];
const { SITES, PROPOSALS, ASKS, GLYPHS } = demo.tables;
const EXECS = ["scan", "watch", "chorus", "ithren", "open", "evidence", "neither", "shared", "withdraw", "disable", "return", "retreat"];
const any = {
  SET_ORDER: () => { const key = pick(Object.keys(ORDERS)); return { type: "SET_ORDER", key, value: pick(ORDERS[key]) }; },
  BEGIN_WATCH: () => ({ type: "BEGIN_WATCH" }),
  TO_BRIEFING: () => ({ type: "TO_BRIEFING" }),
  ASK: () => ({ type: "ASK", who: pick(Object.keys(ASKS)) }),
  CHOOSE_PROPOSAL: () => ({ type: "CHOOSE_PROPOSAL", id: pick(Object.keys(PROPOSALS)) }),
  OBSERVE: () => ({ type: "OBSERVE", site: pick(Object.keys(SITES)) }),
  GUESS: () => ({ type: "GUESS", glyph: pick(Object.keys(GLYPHS)), meaning: pick(MEANINGS) }),
  CHECK: () => ({ type: "CHECK" }),
  LEAVE_AWAY: () => ({ type: "LEAVE_AWAY" }),
  POWER: () => ({ type: "POWER", sys: pick(["shields", "sensors", "comms", "tactical"]), d: pick([-1, 1]) }),
  TICK: () => ({ type: "TICK" }),
  HAIL: () => ({ type: "HAIL", tone: pick(["courteous", "purpose", "claim", "accord"]) }),
  POSTURE: () => ({ type: "POSTURE", level: pick([1, 2, 3]) }),
  RESPECT_HOLD: () => ({ type: "RESPECT_HOLD" }),
  OVERRIDE_HOLD: () => ({ type: "OVERRIDE_HOLD" }),
  DECIDE: () => ({ type: "DECIDE", ap: pick(["hidden", "sanctioned", "expose", "accord"]) }),
  EXEC: () => ({ type: "EXEC", choice: pick(EXECS) }),
  TO_TAG: () => ({ type: "TO_TAG" })
};

function play(disorderly) {
  const s = demo.initialState();
  const commands = [], options = [];
  const send = c => {
    if (c.type === "EXEC" && s.scene === "execute")
      options.push(demo.execOptions(s).map(o => ({ id: o.id, title: o.title, text: o.text, why: o.disabled ? o.why : null })));
    commands.push(c);
    demo.apply(s, c);
  };
  // Disorderly captains also press buttons that are not on the screen.
  const noise = () => { if (disorderly && chance(0.3)) send(any[pick(Object.keys(any))]()); };

  for (let i = 0; i < 3; i++) send(any.SET_ORDER());
  send(any.BEGIN_WATCH()); noise();
  send(any.TO_BRIEFING());
  for (let i = 0; i < 3; i++) if (chance(0.4)) send(any.ASK());
  noise();
  send(any.CHOOSE_PROPOSAL());
  const skill = random();
  const stay = pick([1, 3, 8]);
  for (let i = 0; i < stay; i++) {
    send(any.OBSERVE());
    for (const g of Object.keys(GLYPHS))
      if (chance(0.7)) send(chance(skill) ? { type: "GUESS", glyph: g, meaning: GLYPHS[g].truth } : { ...any.GUESS(), glyph: g });
    if (chance(0.5)) send(any.CHECK());
    noise();
  }
  send(any.LEAVE_AWAY());

  const goal = pick(["hidden", "sanctioned", "expose", "accord", "accord", "force", "drift"]);
  const talk = pick([0.02, 0.15]), push = goal === "accord" ? 0.01 : 0.05;
  const earliest = 15 + Math.floor(random() * 40);
  if (goal === "accord") { send({ type: "HAIL", tone: "courteous" }); if (chance(0.7)) send({ type: "HAIL", tone: "purpose" }); }
  for (let i = 0; i < 400 && !(s.st && s.st.decided); i++) {
    send(any.TICK()); noise();
    if (chance(talk)) send(any.HAIL());
    if (chance(0.15)) send(any.POWER());
    if (chance(push)) send(any.POSTURE());
    if (goal === "accord" && s.st && !s.st.accordOpen && chance(0.2)) send({ type: "HAIL", tone: "accord" });
    if (goal === "force" && i > earliest) {
      send({ type: "POWER", sys: "shields", d: -1 }); send({ type: "POWER", sys: "tactical", d: 1 });
      send({ type: "POSTURE", level: 3 });
    }
    if (s.st && s.st.hold) send(chance(0.5) ? any.RESPECT_HOLD() : any.OVERRIDE_HOLD());
    if (i > earliest && PROPOSALS && !["force", "drift"].includes(goal)) send({ type: "DECIDE", ap: goal });
  }
  noise();
  for (let i = 0; i < 60 && s.scene === "execute"; i++) send(any.EXEC());
  if (chance(0.8)) send(any.TO_TAG());
  return { commands: commands.map(rename), options, state: describe(s) };
}

// The C# commands use slightly fuller field names.
function rename(c) {
  switch (c.type) {
    case "SET_ORDER": return { type: c.type, value: c.value };
    case "CHOOSE_PROPOSAL": return { type: c.type, plan: c.id };
    case "GUESS": return { type: c.type, glyph: c.glyph, meaning: c.meaning || null };
    case "POWER": return { type: c.type, system: c.sys, change: c.d };
    case "DECIDE": return { type: c.type, approach: c.ap };
    default: return c;
  }
}

const tenths = v => Math.round(v * 10) / 10; // drops JavaScript's rounding noise
const keys = o => Object.keys(o).filter(k => o[k]).sort();
function describe(s) {
  return {
    ...s, exposure: tenths(s.exposure), asked: keys(s.asked), facts: keys(s.facts), locked: keys(s.locked),
    guess: Object.fromEntries(keys(s.guess).map(k => [k, s.guess[k]])),
    st: s.st && { ...s.st, dravec: tenths(s.st.dravec), hold: !!s.st.hold, hails: keys(s.st.hails) },
    available: ["hidden", "sanctioned", "expose", "accord"].map(ap => demo.approachAvailable(s, ap).why || "")
  };
}

print(JSON.stringify(demo.tables));
for (let i = 0; i < games; i++) print(JSON.stringify(play(i % 3 === 2)));
