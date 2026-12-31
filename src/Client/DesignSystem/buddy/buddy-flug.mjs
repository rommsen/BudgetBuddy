// Buddys Flug (design-system-bf7ry): der Zeichner aus der freigegebenen Skizze design/skizzen/design-system-bf7ry/flug.html,
// WebGL 2 ohne Bibliothek. Der Client lädt dieses Modul und seine Bilder erst beim Halten auf der Kachel oder vor dem Flug
// nach einem Deploy (src/Client/DesignSystem/BuddyFlight.fs), es steht nicht im Precache (vite.config.js).
//
// buddy-teile.webp (Farben je Teil) und buddy-teile.json (TEILE: Umriss und Tiefe je Teil, Lage im Bild) schreibt
// scripts/teile.mjs. buddy-flamme.webp ist einmalig freigestellt. Wann und welche Route geflogen wird, entscheidet F#.

import TEILE from "./buddy-teile.json";
import atlasUrl from "./buddy-teile.webp";
import flameUrl from "./buddy-flamme.webp";

const SIZE = 2048; // Maß der Figur: Koordinaten der Vorlage, x nach rechts, y nach unten, z zum Betrachter
const AXIS = [970, 1024, 0]; // Drehachse der Figur
const BUFFER = [1600, 1280]; // Zeichenfläche der 3D-Figur in Pixeln
const HEAD = { x: 0.465, y: 0.29, w: 0.456 }; // Kopf im Bild der Figur (Mitte, Breite), zum Andocken an die Kachel

// ---- Matrizen (spaltenweise) ----
const pool = Array.from({ length: 512 }, () => new Float32Array(16)); let next = 0; // Vorrat, damit im Flug kein Speicher aufzuräumen ist
const mat = (...v) => { const o = pool[next++ % 512]; for (let i = 0; i < 16; i++) o[i] = v[i]; return o; };
const mul = (a, b) => { const o = pool[next++ % 512]; for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) o[c * 4 + r] = a[r] * b[c * 4] + a[4 + r] * b[c * 4 + 1] + a[8 + r] * b[c * 4 + 2] + a[12 + r] * b[c * 4 + 3]; return o; };
const all = (...m) => m.reduce(mul);
const T = (x, y, z = 0) => mat(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, x, y, z, 1);
const S = (x, y = x, z = x) => mat(x, 0, 0, 0, 0, y, 0, 0, 0, 0, z, 0, 0, 0, 0, 1);
const rad = Math.PI / 180;
const RZ = (d) => { const c = Math.cos(d * rad), s = Math.sin(d * rad); return mat(c, s, 0, 0, -s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1); }; // im Uhrzeigersinn
const RY = (d) => { const c = Math.cos(d * rad), s = Math.sin(d * rad); return mat(c, 0, -s, 0, 0, 1, 0, 0, s, 0, c, 0, 0, 0, 0, 1); }; // Gesicht nach rechts
const RX = (d) => { const c = Math.cos(d * rad), s = Math.sin(d * rad); return mat(1, 0, 0, 0, 0, c, -s, 0, 0, s, c, 0, 0, 0, 0, 1); }; // nach vorn beugen
const at = (m, [x, y, z]) => [0, 1, 2].map((r) => m[r] * x + m[4 + r] * y + m[8 + r] * z + m[12 + r]);
const about = ([x, y, z], ...m) => all(T(x, y, z), ...m, T(-x, -y, -z)); // Drehung um ein Gelenk

// ---- Zeichner: WebGL 2 ohne Bibliothek ----
const program = (gl, vs, fs) => {
  const p = gl.createProgram();
  for (const [type, text] of [[gl.VERTEX_SHADER, vs], [gl.FRAGMENT_SHADER, fs]]) { const s = gl.createShader(type); gl.shaderSource(s, "#version 300 es\nprecision highp float;\n" + text); gl.compileShader(s); if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s)); gl.attachShader(p, s); }
  ["pos", "nrm", "uv", "out_"].forEach((n, i) => gl.bindAttribLocation(p, i, n)); gl.linkProgram(p);
  const u = {}; for (let i = 0; i < gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); i++) { const n = gl.getActiveUniform(p, i).name; u[n] = gl.getUniformLocation(p, n); }
  return { p, u };
};
function createScene(gl, scene, atlas, fire) {
  const VIEW = "uniform vec4 view, crop; vec4 project(vec3 q){ float w=(view.z-q.z)/view.z; vec2 s=(q.xy-view.xy*.5)+(view.xy*.5-crop.xy)*w; return vec4(s.x/crop.z*2.-w, w-s.y/crop.w*2., -q.z/view.w*w, w); }"; // crop: Ausschnitt des Fensters (x, y, Breite, Höhe)
  const solid = program(gl, `in vec3 pos,nrm,out_; in vec2 uv; uniform mat4 world,local; uniform float grow; ${VIEW}
    out vec2 t, rest; out vec3 n0,n1; out vec2 fig;
    void main(){ vec4 l=local*vec4(pos+out_*grow,1.); fig=l.xy; rest=pos.xy; t=uv; n0=nrm; n1=mat3(world)*mat3(local)*nrm; gl_Position=project((world*l).xyz); }`,
    `in vec2 t, rest; in vec3 n0,n1; in vec2 fig; uniform sampler2D tex; uniform float face; uniform vec4 spot[3], look[3], area[3]; /* Augen und Mund: Mitte und Größe, Versatz und Maß, Lage im Bild */ uniform vec4 flank; uniform float line; uniform vec2 clip; out vec4 c;
    vec3 paint(vec3 c){ float lod=log2(max(1.,length(fwidth(rest))*.625)); for(int i=0;i<3;i++){ vec2 up=vec2(0.,i<2?8.:0.), q=((rest-spot[i].xy-look[i].xy-up)/look[i].zw+up)/spot[i].zw+.5;
      if(q.x>0.&&q.y>0.&&q.x<1.&&q.y<1.){ vec4 e=textureLod(tex,area[i].xy+q*area[i].zw,lod); c=c*(1.-e.a)+e.rgb; } } return c; }
    void main(){ if(fig.x>clip.x||fig.y>clip.y) discard; if(line>.5){ c=vec4(.059,.129,.243,1.); return; }
      vec3 L=normalize(vec3(.5,-.6,.62)), a=normalize(n0), b=normalize(n1);
      float s=clamp(1.+.42*(dot(b,L)-dot(a,L)),.5,1.28); 
      float side=flank.a*smoothstep(.2,.75,b.z)*(1.-smoothstep(.05,.5,abs(a.z))); // schmaler Lichtrand der Vorlage wird im Profil nicht zur Fläche
      vec3 col=texture(tex,t).rgb; if(face>.5) col=paint(col); c=vec4(mix(col,flank.rgb,side)*s,1.); }`);
  const flat = program(gl, `in vec3 pos; in vec2 uv; uniform mat4 world; ${VIEW} out vec2 t; void main(){ t=uv; gl_Position=project((world*vec4(pos,1.)).xyz); }`,
    `in vec2 t; uniform sampler2D tex; out vec4 c; void main(){ c=texture(tex,t); }`);

  const mesh = (rows) => { // rows: Ringe aus { pos, nrm, uv }, gleich viele Punkte je Ring; null trennt
    const v = [], ix = []; let last = -1;
    for (const row of rows) { if (!row) { last = -1; continue; } const start = v.length / 11; row.forEach((q) => v.push(...q.pos, ...q.nrm, ...q.uv, ...(q.out ?? q.nrm)));
      if (last >= 0) for (let i = 0; i < row.length - 1; i++) ix.push(last + i, start + i, last + i + 1, last + i + 1, start + i, start + i + 1); last = start; }
    const vao = gl.createVertexArray(); gl.bindVertexArray(vao);
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(v), gl.STATIC_DRAW);
    [[0, 3, 0], [1, 3, 12], [2, 2, 24], [3, 3, 32]].forEach(([i, n, o]) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, 44, o); });
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint16Array(ix), gl.STATIC_DRAW);
    return { vao, n: ix.length };
  };
  const [AW, AH] = TEILE.size, unit = (v) => { const l = Math.hypot(...v) || 1; return v.map((k) => k / l); };
  // Ein Teil: Umriss als Radius je Winkel, nach vorn und hinten aufgeblasen. Farbe von vorn projiziert.
  const inflate = (n, d) => {
    const N = d.R.length, [cx, cy, cz] = d.c, soft = n === "rumpf" ? 0.72 : n === "kopf" ? 0.88 : 1;
    const point = (i, f) => { const a = (i / N) * 2 * Math.PI, r = d.R[((i % N) + N) % N] * Math.sin(f), k = Math.cos(f); return [cx + Math.cos(a) * r, cy + Math.sin(a) * r, cz + Math.sign(k) * d.H * Math.abs(k) ** soft]; };
    const ring = (f, back) => Array.from({ length: N + 1 }, (_, i) => {
      const pos = point(i, f), e = 0.02, a = point(i - 1, f), b = point(i + 1, f), g = point(i, Math.max(0.001, f - e)), h = point(i, Math.min(Math.PI - 0.001, f + e));
      const s = [0, 1, 2].map((k) => b[k] - a[k]), t = [0, 1, 2].map((k) => h[k] - g[k]);
      let nrm = f < 0.03 ? [0, 0, 1] : f > Math.PI - 0.03 ? [0, 0, -1] : unit([s[1] * t[2] - s[2] * t[1], s[2] * t[0] - s[0] * t[2], s[0] * t[1] - s[1] * t[0]]);
      if (nrm[0] * (pos[0] - cx) + nrm[1] * (pos[1] - cy) + nrm[2] * (pos[2] - cz) < 0) nrm = nrm.map((k) => -k);
      const u = (pos[0] - d.box[0]) / d.box[2], v = (pos[1] - d.box[1]) / d.box[3], [px, py, pw, ph] = TEILE.pos[back && d.back ? n + "-rueck" : n];
      // Die Kontur wächst auf dem Strahl aus der Mitte, nicht entlang der Normalen: So kreuzt sie sich in Kerben nicht.
      const ray = unit([pos[0] - cx, pos[1] - cy, pos[2] - cz]), far = 1 / Math.max(0.6, ray[0] * nrm[0] + ray[1] * nrm[1] + ray[2] * nrm[2]);
      return { pos, nrm, out: ray.map((k) => k * far), uv: [(px + u * pw) / AW, (py + v * ph) / AH] };
    });
    const M = 9, f = (j) => (j / M) * (Math.PI / 2);
    const front = Array.from({ length: M + 1 }, (_, j) => ring(Math.max(0.001, f(j)), false)), rear = Array.from({ length: M + 1 }, (_, j) => ring(Math.min(Math.PI - 0.001, Math.PI / 2 + f(j)), true));
    return n === "kopf" ? [{ ...mesh(front), face: true }, mesh(rear)] : [mesh([...front, null, ...rear])];
  };
  const coin = (() => { // Scheibe um den Ursprung
    const N = 64, r = 177, h = 30, [px, py, pw, ph] = TEILE.pos.muenze, [ex, ey, ew, eh] = TEILE.pos.muenzrand;
    const disc = (k, z) => Array.from({ length: N + 1 }, (_, i) => { const a = (i / N) * 2 * Math.PI, c = Math.cos(a) * k, s = Math.sin(a) * k; return { pos: [c * r, s * r, z], nrm: [0, 0, Math.sign(z)], uv: [(px + (0.5 + 0.49 * c * Math.sign(z)) * pw) / AW, (py + (0.5 + 0.49 * s) * ph) / AH] }; });
    const side = (z) => Array.from({ length: N + 1 }, (_, i) => { const a = (i / N) * 2 * Math.PI; return { pos: [Math.cos(a) * r, Math.sin(a) * r, z], nrm: [Math.cos(a), Math.sin(a), 0], uv: [(ex + 1 + (i / N) * (ew - 2)) / AW, (ey + eh / 2) / AH] }; });
    return mesh([disc(0.001, h), disc(1, h), null, side(h), side(-h), null, disc(1, -h), disc(0.001, -h)]);
  })();
  const NONE = [0, 0, 0, 0], FLANK = { rumpf: [0.12, 0.58, 0.38, 0.8], kopf: [0.14, 0.6, 0.4, 0.55] }; // Farbe der Flanken im Profil
  const quad = mesh([[0, 1].map((x) => ({ pos: [x, 0, 0], nrm: [0, 0, 1], uv: [x, 0] })), [0, 1].map((x) => ({ pos: [x, 1, 0], nrm: [0, 0, 1], uv: [x, 1] }))]);
  const parts = Object.fromEntries(Object.entries(TEILE.parts).map(([n, d]) => [n, inflate(n, d)]));

  const texture = (source) => { const t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, source); gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE); return t; };
  const atlasTex = texture(atlas), fireTex = texture(fire);
  // Gesicht: Augen und Mund setzt der Shader aufs Visier. Ein neu gemaltes Bild hochzuladen kostet in Firefox bis 50 ms.
  const FACE = ["auge-l", "auge-r", "mund"], look = new Float32Array(12);
  gl.useProgram(solid.p);
  gl.uniform4fv(solid.u["spot[0]"], FACE.flatMap((n) => [...TEILE.sprites[n].c, ...TEILE.sprites[n].s]));
  const AREA = Object.fromEntries(["gruen", "gelb", "rot"].map((mood) => [mood, new Float32Array(FACE.flatMap((n) => { const [x, y, w, h] = TEILE.pos[mood === "gruen" ? n : `${n}-${mood}`]; return [x / AW, y / AH, w / AW, h / AH]; }))])); // Lage von Augen und Mund je Gesicht
  gl.enable(gl.DEPTH_TEST); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
  return {
    lost: () => gl.isContextLost(),
    finish() { gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4)); }, // wartet, bis die Grafikkarte fertig ist
    clear() { gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT); },
    // Zeichnet nur den Ausschnitt um Buddy und schiebt die Fläche per CSS an ihre Stelle. Ihre Größe in Pixeln bleibt fest,
    // sonst legt der Browser sie im Flug neu an. Passt der Ausschnitt nicht in voller Schärfe hinein, wird er gröber.
    place([x, y, w, h], dpr, quality) {
      const k = Math.min(dpr * quality, BUFFER[0] / w, BUFFER[1] / h), pw = Math.max(1, Math.round(w * k)), ph = Math.max(1, Math.round(h * k));
      gl.viewport(0, BUFFER[1] - ph, pw, ph); scene.style.transform = `translate3d(${x}px,${y}px,0) scale(${w / pw},${h / ph})`;
    },
    // list: [Teil, Matrix in der Figur]; coinM: Matrix der Münze; flameM: Fläche der Flamme im Fenster
    draw(world, list, coinM, flameM, p, view, clip, crop, mood) {
      this.clear();
      look.set([p.eyeX, p.eyeY, 1, p.lidL, p.eyeX, p.eyeY, 1, p.lidR, p.eyeX * 0.6, p.eyeY * 0.6, p.mouthX, p.mouthY]);
      gl.useProgram(flat.p); gl.uniform4fv(flat.u.view, view); gl.uniform4fv(flat.u.crop, crop); gl.uniformMatrix4fv(flat.u.world, false, flameM);
      gl.bindTexture(gl.TEXTURE_2D, fireTex); gl.enable(gl.BLEND); gl.depthMask(false); gl.disable(gl.CULL_FACE); gl.bindVertexArray(quad.vao); gl.drawElements(gl.TRIANGLES, quad.n, gl.UNSIGNED_SHORT, 0); gl.depthMask(true); gl.disable(gl.BLEND);
      gl.useProgram(solid.p); gl.uniform4fv(solid.u.view, view); gl.uniform4fv(solid.u.crop, crop); gl.uniform2fv(solid.u.clip, clip); gl.uniformMatrix4fv(solid.u.world, false, world); gl.uniform4fv(solid.u["look[0]"], look); gl.uniform4fv(solid.u["area[0]"], AREA[mood]); gl.enable(gl.CULL_FACE); gl.bindTexture(gl.TEXTURE_2D, atlasTex);
      const pass = (line) => { gl.uniform1f(solid.u.line, line); gl.uniform1f(solid.u.grow, line ? 21 : 0); gl.cullFace(line ? gl.BACK : gl.FRONT);
        for (const [n, m] of list) { gl.uniformMatrix4fv(solid.u.local, false, m); gl.uniform4fv(solid.u.flank, FLANK[n] ?? NONE); for (const g of parts[n]) { gl.uniform1f(solid.u.face, g.face ? 1 : 0); gl.bindVertexArray(g.vao); gl.drawElements(gl.TRIANGLES, g.n, gl.UNSIGNED_SHORT, 0); } } };
      pass(1); pass(0);
      gl.disable(gl.CULL_FACE); gl.uniform1f(solid.u.face, 0); gl.uniform4fv(solid.u.flank, NONE); gl.uniformMatrix4fv(solid.u.local, false, coinM); gl.bindTexture(gl.TEXTURE_2D, atlasTex); gl.bindVertexArray(coin.vao); gl.drawElements(gl.TRIANGLES, coin.n, gl.UNSIGNED_SHORT, 0);
    },
  };
}

// Funken und Schein: eigene kleine Fläche über das ganze Fenster, je Funke ein Viereck mit weichem Rand, additiv
const SOFT = 0.6, MAX = 400; // geringe Auflösung reicht, die Funken sind weich
function createSparks(gl, canvas) {
  const { p, u } = program(gl, "in vec4 pos; in vec4 nrm; uniform vec2 size; out vec2 q; out vec4 k; void main(){ q=pos.zw; k=nrm; gl_Position=vec4(pos.x/size.x*2.-1.,1.-pos.y/size.y*2.,0.,1.); }",
    `in vec2 q; in vec4 k; out vec4 c; void main(){ float d=length(q); if(d>1.) discard; // k: Farbe, bei negativer Stärke der weiche Schein der Düse
      float a=k.a<0. ? -k.a*(1.-d)*(1.-d) : k.a*(smoothstep(.36,.24,d)+.3*(1.-d)*(1.-d)); vec3 f=k.a<0. ? k.rgb : mix(k.rgb,vec3(1.,.93,.75),smoothstep(.3,.0,d)); c=vec4(f*a,a); }`);
  const data = new Float32Array(MAX * 48), buffer = gl.createBuffer(), corner = [[-1, -1], [1, -1], [-1, 1], [-1, 1], [1, -1], [1, 1]]; let n = 0;
  gl.bindBuffer(gl.ARRAY_BUFFER, buffer); gl.bufferData(gl.ARRAY_BUFFER, data.byteLength, gl.DYNAMIC_DRAW);
  gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 4, gl.FLOAT, false, 32, 0); gl.enableVertexAttribArray(1); gl.vertexAttribPointer(1, 4, gl.FLOAT, false, 32, 16);
  gl.useProgram(p); gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE); gl.clearColor(0, 0, 0, 0);
  return {
    resize(vw, vh) { const w = Math.round(vw * SOFT), h = Math.round(vh * SOFT); if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; } gl.viewport(0, 0, w, h); gl.uniform2f(u.size, vw, vh); },
    add(x, y, r, red, green, blue, a) { if (n >= MAX) return; for (let i = 0; i < 6; i++) { const o = n * 48 + i * 8, [cx, cy] = corner[i]; data[o] = x + cx * r; data[o + 1] = y + cy * r; data[o + 2] = cx; data[o + 3] = cy; data[o + 4] = red; data[o + 5] = green; data[o + 6] = blue; data[o + 7] = a; } n++; },
    flush() { gl.clear(gl.COLOR_BUFFER_BIT); if (n) { gl.bufferSubData(gl.ARRAY_BUFFER, 0, data, 0, n * 48); gl.drawArrays(gl.TRIANGLES, 0, n * 6); } n = 0; },
  };
}

// Die Routen mit „-hoch“ gelten für den Start aus der Leiste unten am Handy (design/skizzen/design-system-jynde/handy.html).
// Wegpunkte: t (0 bis 1), x/y als Anteil des Fensters, s als Breite der Figur (Anteil der Fensterhöhe), r Rolle,
// d Drehung (0 = schaut dich an, + nach rechts, -90 Profil nach links, -180 Rücken), p Beugung nach vorn, je in Grad.
// t0 und t1: wann er neben der Kachel ist (Abflug, Landung).
// Start und Landung (Kachel) kommen dazu. Am Ende steht d auf -360: Er dreht sich vor der Kachel fertig um.
// acts: was Buddy unterwegs tut, mit Anfang und Ende als Anteil des Flugs.
const ROUTES = {
  runde: { ms: 9400, t0: 0.115, t1: 0.89, d0: 34, d1: -238, keys: [
    { t: 0.215, x: 0.36, y: 0.68, s: 0.36, d: 56, p: 22 }, { t: 0.32, x: 0.61, y: 0.6, s: 0.7, d: 30, p: 11 }, { t: 0.4, x: 0.69, y: 0.55, s: 0.83, d: 2 },
    { t: 0.5, x: 0.7, y: 0.54, s: 0.85, d: -6 }, { t: 0.61, x: 0.7, y: 0.52, s: 0.82, d: -10 }, { t: 0.7, x: 0.64, y: 0.38, s: 0.6, d: -84, p: 14 }, { t: 0.8, x: 0.36, y: 0.21, s: 0.27, d: -150, p: 28 } ],
    acts: [["winken", 0.32, 0.48], ["zwinkern", 0.41, 0.45], ["wurf", 0.48, 0.63]] },
  nah: { ms: 8200, t0: 0.12, t1: 0.88, d0: 60, d1: -238, keys: [
    { t: 0.29, x: 0.6, y: 0.2, s: 0.17, d: 112, p: 26 }, { t: 0.41, x: 0.84, y: 0.36, s: 0.34, d: 54, p: 13 }, { t: 0.53, x: 0.66, y: 0.58, s: 1.05, d: -4 }, { t: 0.62, x: 0.53, y: 0.62, s: 1.4, d: -8 },
    { t: 0.72, x: 0.33, y: 0.52, s: 0.8, d: -84, p: 14 }, { t: 0.8, x: 0.19, y: 0.31, s: 0.33, d: -150, p: 24 } ],
    acts: [["winken", 0.48, 0.68], ["zwinkern", 0.58, 0.63]] },
  "runde-hoch": { ms: 9400, t0: 0.115, t1: 0.9, d0: 34, d1: -238, keys: [
    { t: 0.215, x: 0.56, y: 0.7, s: 0.42, d: 56, p: 22 }, { t: 0.32, x: 0.6, y: 0.53, s: 0.8, d: 30, p: 11 }, { t: 0.4, x: 0.53, y: 0.46, s: 1, d: 2 },
    { t: 0.5, x: 0.51, y: 0.45, s: 1.02, d: -6 }, { t: 0.6, x: 0.52, y: 0.43, s: 0.98, d: -10 }, { t: 0.68, x: 0.6, y: 0.29, s: 0.6, d: -84, p: 14 }, { t: 0.755, x: 0.38, y: 0.24, s: 0.34, d: -130, p: 24 }, { t: 0.83, x: 0.2, y: 0.5, s: 0.24, d: -170, p: 24 } ],
    acts: [["winken", 0.32, 0.48], ["zwinkern", 0.41, 0.45], ["wurf", 0.48, 0.63]] },
  "nah-hoch": { ms: 8200, t0: 0.12, t1: 0.9, d0: 60, d1: -238, keys: [
    { t: 0.27, x: 0.66, y: 0.36, s: 0.24, d: 100, p: 26 }, { t: 0.4, x: 0.74, y: 0.3, s: 0.42, d: 54, p: 13 }, { t: 0.53, x: 0.55, y: 0.46, s: 1.1, d: -4 }, { t: 0.62, x: 0.5, y: 0.5, s: 1.42, d: -8 },
    { t: 0.71, x: 0.36, y: 0.36, s: 0.8, d: -84, p: 14 }, { t: 0.81, x: 0.22, y: 0.5, s: 0.32, d: -160, p: 24 } ],
    acts: [["winken", 0.48, 0.68], ["zwinkern", 0.58, 0.63]] },
};
let view3d = null, sparkle = null;

// Kubischer Spline durch alle Punkte, an den Enden Stillstand. Auch die Beschleunigung ist stetig: kein Ruck am Wegpunkt.
const curve = (ks, f) => {
  const v = ks.map(f), n = ks.length, h = ks.slice(1).map((k, i) => k.t - ks[i].t), m = new Array(n).fill(0), c = new Array(n).fill(0), g = new Array(n).fill(0);
  for (let i = 1; i < n - 1; i++) { // Steigungen m: h[i] m[i-1] + 2 (h[i-1] + h[i]) m[i] + h[i-1] m[i+1] = q
    const q = 3 * ((h[i] * (v[i] - v[i - 1])) / h[i - 1] + (h[i - 1] * (v[i + 1] - v[i])) / h[i]), w = 2 * (h[i - 1] + h[i]) - h[i] * c[i - 1];
    c[i] = h[i - 1] / w; g[i] = (q - h[i] * g[i - 1]) / w;
  }
  for (let i = n - 2; i > 0; i--) m[i] = g[i] - c[i] * m[i + 1];
  return (t) => {
    let i = 0;
    while (i < n - 2 && t > ks[i + 1].t) i++;
    const u = Math.min(1, Math.max(0, (t - ks[i].t) / h[i])), u2 = u * u, u3 = u2 * u;
    return (2 * u3 - 3 * u2 + 1) * v[i] + (u3 - 2 * u2 + u) * h[i] * m[i] + (3 * u2 - 2 * u3) * v[i + 1] + (u3 - u2) * h[i] * m[i + 1];
  };
};
const smooth = (a, b, t) => { const u = Math.min(1, Math.max(0, (t - a) / (b - a))); return u * u * (3 - 2 * u); };

// Haltung zum Zeitpunkt t. Grundbewegung aus dem Flug, dazu die acts der Route. Winkel in Grad.
let blinkAt = 0;
const pose = (t, now, acts, { lean, speed, away }) => {
  const p = { armL: 0, foreL: 0, armR: 0, foreR: 0, headZ: 0, headY: 0, headX: 0, lift: 0, eyeX: 0, eyeY: 0, lidL: 1, lidR: 1, mouthX: 1, mouthY: 1, air: 0, spin: 0, side: 0, caught: false };
  p.armL = (speed * 40 + Math.sin(now / 420) * 4) * away; p.foreL = (speed * 14 + Math.sin(now / 420 - 0.7) * 5) * away; // Fahrtwind: der freie Arm schwingt nach
  p.armR = Math.sin(now / 510) * 2.5 * away; p.foreR = Math.sin(now / 510 - 0.8) * 3 * away;
  p.headZ = (-lean * 5 + Math.sin(now / 640) * 2) * away; p.headX = -12 * speed * away; p.lift = Math.sin(now / 260 - 0.9) * 5 * away * (1 - speed);
  if (now > blinkAt + 150) blinkAt = now + 1200 + Math.random() * 2200;
  if (now > blinkAt) p.lidL = p.lidR = 1 - 0.92 * Math.sin((Math.PI * (now - blinkAt)) / 150);
  for (const [what, from, to] of acts) {
    if (t < from || t > to) continue;
    const u = (t - from) / (to - from), hold = smooth(0, 0.2, u) * (1 - smooth(0.8, 1, u));
    if (what === "winken") {
      p.armL += (96 - p.armL) * hold; p.foreL += (14 + 27 * Math.sin(u * Math.PI * 8) - p.foreL) * hold;
      p.headZ += (5 + 2.5 * Math.sin(u * Math.PI * 8)) * hold; p.mouthX += 0.12 * hold; p.mouthY += 0.3 * hold;
    } else if (what === "zwinkern") {
      p.lidR = Math.min(p.lidR, 1 - 0.92 * Math.min(1, 1.6 * Math.sin(Math.PI * u))); p.lidL = 1;
    } else if (what === "wurf") {
      // Ausholen, werfen, nachsehen, fangen, nachfedern. Die Münze steigt senkrecht und nach außen, weg vom Kopf.
      const f = Math.min(1, Math.max(0, (u - 0.18) / 0.62));
      const dip = smooth(0, 0.13, u) * (1 - smooth(0.13, 0.2, u)), push = smooth(0.13, 0.22, u) * (1 - smooth(0.22, 0.5, u));
      const after = u > 0.8 ? Math.sin((u - 0.8) * 5 * Math.PI * 2) * (1 - (u - 0.8) * 5) : 0;
      p.air = 4 * f * (1 - f); p.spin = 360 * 3 * f; p.side = Math.sin(Math.PI * f); p.caught = u > 0.8;
      p.foreR += 14 * dip - 6 * push + 9 * after; p.armR += 6 * dip - 5 * push + 4 * after;
      const look = smooth(0.12, 0.3, u) * (1 - smooth(0.78, 0.95, u));
      p.headY += 24 * look; p.headX -= 17 * p.air; p.eyeX += 14 * look; p.eyeY -= 14 * p.air; p.mouthY += 0.45 * after ** 2 + 0.2 * p.air;
    }
  }
  return p;
};

// Gelenke: aus der Haltung die Matrix je Teil (in Koordinaten der Figur)
const COIN = [1688, 703, 6], COIN_YAW = -21;
const joints = (p) => {
  const I = S(1), h = mul(T(0, p.lift), about([975, 900, 0], RZ(p.headZ), RY(p.headY), RX(p.headX)));
  const al = about([588, 1078, 60], RZ(p.armL)), fl = mul(al, about([512, 1149, 74], RZ(p.foreL)));
  const ar = about([1262, 1040, 0], RZ(p.armR)), fr = mul(ar, about([1452, 1100, 0], RZ(p.foreR)));
  const rest = at(fr, COIN), c = [rest[0] + 95 * p.side, rest[1] - 470 * p.air, rest[2] + 60 * p.side];
  return { list: [["rumpf", I], ["duese", I], ["hals", I], ["kugel-l", I], ["kugel-r", ar], ["oberarm-r", ar], ["elbogen-r", fr], ["unterarm-r", fr], ["daumen", fr], ["finger-r", fr],
    ["oberarm-l", al], ["unterarm-l", fl], ["finger-l1", fl], ["finger-l2", fl], ["kopf", h], ["ohr-l", h], ["ohr-r", h]],
    coin: all(T(...c), RZ(p.armR + p.foreR), RX(p.spin), RY(COIN_YAW)), coinAt: c };
};

// Laden, übersetzen und einmal unsichtbar zeichnen, damit beim Abflug nichts mehr stockt. Läuft beim Halten schon mit.
// true, wenn Buddy fliegen kann. Ohne WebGL 2 false, dann lädt es auch keine Bilder.
let warm = null;
export const prepare = (stage) => (warm ??= (async () => {
  const part = (id) => stage.querySelector(`[data-testid="${id}"]`);
  const scene = part("buddy-figur"), canvas = part("buddy-funken"), atlas = part("buddy-teile"), fire = part("buddy-flamme");
  [scene.width, scene.height] = BUFFER;
  const gl = scene.getContext("webgl2", { alpha: true, antialias: true, premultipliedAlpha: true });
  const glSparks = gl && canvas.getContext("webgl2", { alpha: true, antialias: false, depth: false, premultipliedAlpha: true });
  if (!gl || !glSparks) return false;
  atlas.src = atlasUrl; fire.src = flameUrl;
  await Promise.all([atlas.decode(), fire.decode()]);
  view3d = createScene(gl, scene, atlas, fire); sparkle = createSparks(glSparks, canvas);
  sparkle.resize(innerWidth, innerHeight); sparkle.add(0, 0, 1, 0, 0, 0, 0.01); sparkle.flush(); sparkle.flush();
  const p = pose(0, performance.now(), [], { lean: 0, speed: 0, away: 0 }), j = joints(p);
  view3d.place([0, 0, 960, 768], 2, 1);
  view3d.draw(S(0.2), j.list, j.coin, S(100, 100, 1), p, [960, 768, 4000, 1000], [1e6, 1e6], [0, 0, 960, 768], "gruen"); view3d.finish(); view3d.clear();
  return true;
})().catch((e) => { console.warn("Buddy fliegt nicht:", e); warm = null; return false; }));

// Fliegt die Route ("runde" oder "nah") aus der Kachel und zurück. Erst nach prepare() rufen. Erfüllt sich mit true,
// wenn Buddy gelandet, der letzte Funke verloschen und die Kachel wieder ruhig ist; danach läuft kein requestAnimationFrame mehr. Hat die
// Grafikkarte die Fläche inzwischen verworfen, fliegt er nicht (false). Verschwindet die Kachel im Flug, endet er sofort (false):
// Leiste am Handy ausgeblendet oder Breite gewechselt. Verschiebt sie sich, etwa mit der Adressleiste, landet er am neuen Ort. Bei einem Fehler im Flug verschwindet die Bühne,
// der Kopf steht wieder in der Kachel, und das Promise wird abgelehnt.
// `face` ist Buddys Gesicht ("gruen", "gelb", "rot"): `shown()` das gezeigte, `wanted()` das zum Budgetstatus, `swap()`
// meldet den Tausch im Flug (design-system-de2yr).
export const fly = (stage, tile, name, face) => new Promise((done, fail) => {
  if (view3d.lost()) { done(false); return; }
  const head = tile.querySelector("img"), box = tile.getBoundingClientRect();
  const from = { x: box.left + box.width / 2, y: box.top + box.height / 2, w: box.width };
  const vw = innerWidth, vh = innerHeight, unit = Math.min(vh, vw * 0.8), dpr = Math.min(2, devicePixelRatio || 1);
  const low = from.y > vh / 2; // Start aus der Leiste unten
  const route = ROUTES[low ? `${name}-hoch` : name], total = route.ms, { t0, t1 } = route;
  const w0 = (from.w * 0.94) / HEAD.w; // in dieser Größe deckt sich der Kopf der Figur mit dem Kopf in der Kachel
  const dock = { x: from.x + (0.5 - HEAD.x) * w0, y: from.y + (0.5 - HEAD.y) * w0, s: w0, r: 0, d: 0, p: 0 };
  const beside = (t, d) => ({ t, x: from.x + vw * (low ? 0.1 : 0.06), y: from.y + vh * (low ? -0.1 : 0.09), s: Math.max(w0 * 1.6, unit * 0.11), r: 0, d, p: 8 });
  const last = route.keys.at(-1), lastRoll = last.r ?? 0, turns = Math.round((route.d1 - 98) / 360) * 360;
  const keys = [{ t: 0, ...dock }, beside(t0, route.d0), ...route.keys.map((k) => ({ t: k.t, x: k.x * vw, y: k.y * vh, s: k.s * unit, r: k.r ?? 0, d: k.d ?? 0, p: k.p ?? 0 })),
    { ...beside(t1, route.d1), y: from.y + vh * (low ? -0.08 : 0.05), r: lastRoll }, { t: 1, ...dock, r: lastRoll, d: turns }];
  const [X, Y, W, R, Dr, P] = [(k) => k.x, (k) => k.y, (k) => Math.log(k.s), (k) => k.r, (k) => k.d, (k) => k.p].map((f) => curve(keys, f));

  sparkle.resize(vw, vh);
  tile.getAnimations().forEach((a) => a.cancel());
  const sparks = [], eye = 2.6 * Math.max(vw, vh);
  const project = ([x, y, z]) => { const w = (eye - z) / eye; return [(x - vw / 2) / w + vw / 2, (y - vh / 2) / w + vh / 2]; };
  let landing = null; // Nachfedern der Kachel
  let t = 0, before = 0, landed = false, lean = 0, due = 0, caught = false, quality = 1, fastest = 100, late = 0, calmed = 0, waited = 0, step = 0;
  blinkAt = performance.now() + 900;

  // Wechselt der Status im Flug: ein Blinzeln von 300 ms, bei geschlossenen Augen tauscht das Gesicht.
  let turnAt = 0, swapped = false;
  const blink = (p, now) => {
    if (!turnAt && face.shown() !== face.wanted()) { turnAt = now; swapped = false; }
    if (!turnAt) return p;
    const u = (now - turnAt) / 300, shut = 1 - 0.95 * Math.sin(Math.PI * Math.min(1, u));
    if (u >= 0.5 && !swapped) { swapped = true; face.swap(); }
    if (u >= 1) turnAt = 0;
    p.lidL *= shut; p.lidR *= shut; p.mouthX *= 0.3 + 0.7 * shut;
    return p;
  };
  // Ein Fehler in einem Bild erreicht das Promise nicht von selbst, der Aufruf kommt vom Browser.
  const frame = (now) => {
    try { draw(now); } catch (e) {
      stage.style.visibility = ""; head.style.opacity = "";
      fail(e);
    }
  };
  const draw = (now) => {
    const spot = landed ? null : tile.getBoundingClientRect();
    if (spot && !spot.width) { view3d.clear(); sparkle.flush(); stage.style.visibility = ""; head.style.opacity = ""; done(false); return; }
    const gap = before ? now - before : 0; before = now;
    // Erst zeichnen, dann starten: Die ersten Bilder nach dem Einblenden hängen, da steht Buddy noch deckungsgleich in der Kachel.
    if (calmed < 4 && waited++ < 40) calmed = gap > 0 && gap < 22 ? calmed + 1 : 0;
    const running = calmed >= 4 || waited >= 40;
    // Die Uhr läuft geglättet: Ein verspätetes Bild gibt eine kurze Pause, keinen Sprung nach vorn.
    if (running) { step = step ? step + (Math.min(gap, step * 2) - step) * 0.15 : Math.min(gap, 17); }
    const dt = running ? step : 0;
    // Kommt die Grafikkarte dauerhaft nicht nach, wird Buddy in kleinen Schritten gröber, höchstens auf 70 %.
    if (running && gap > 4) { fastest = Math.min(fastest, gap); late = Math.max(0, late + (gap > fastest * 1.5 ? 2 : -1)); if (late > 24 && quality > 0.7) { quality = Math.max(0.7, quality - 0.04); late = 12; } }
    t = Math.min(1, t + dt / total);
    const near = spot ? smooth(t1 - 0.1, 1, t) : 0; // Anteil der Verschiebung der Kachel seit dem Abflug
    const x = X(t) + (near && (spot.left + spot.width / 2 - from.x) * near), y = Y(t) + (near && (spot.top + spot.height / 2 - from.y) * near), w = Math.exp(W(t)), e = 0.004, per = 2 * e * (total / 1000);
    const vx = (X(Math.min(1, t + e)) - X(Math.max(0, t - e))) / per, vy = (Y(Math.min(1, t + e)) - Y(Math.max(0, t - e))) / per;
    const speed = Math.min(1, Math.hypot(vx, vy) / (vw * 0.5));
    const go = t * (0.11 / t0), back = 1 - (1 - t) * (0.06 / (1 - t1)); // Zeit von Abflug und Landung, für jede Route gleich gezählt
    const away = smooth(0, 0.1, go) * (1 - smooth(0.92, 1, back)); // 0 an der Kachel, 1 im freien Flug
    lean += (Math.tanh(vx / (vw * 0.45)) - lean) * Math.min(1, dt / 90);
    const bob = Math.sin(now / 260) * w * 0.012 * away * (1 - speed);

    if (!landed) {
      const k = w / SIZE, p = pose(t, now, route.acts, { lean, speed, away }), j = joints(blink(p, now));
      const world = all(T(x + (AXIS[0] - 1024) * k, y + bob), S(k), RZ(R(t) + lean * 13 * away), RY(Dr(t)), RX(P(t) * away), T(-AXIS[0], -AXIS[1]));
      // Flamme: steht immer zum Betrachter, folgt aber der Achse des Körpers
      const n0 = at(world, [970, 1615, 0]), n1 = at(world, [970, 1815, 0]), dx = (n1[0] - n0[0]) / 200, dy = (n1[1] - n0[1]) / 200, ang = Math.atan2(dy, dx) / rad - 90;
      const long = Math.max(0.5, Math.hypot(dx, dy) / k), thrust = (0.82 + speed * 0.75 + Math.sin(now / 31) * 0.05 + Math.sin(now / 17) * 0.04) * long;
      const flameM = all(T(n0[0], n0[1], n0[2]), RZ(ang), S(k * SIZE * (0.94 + speed * 0.12), k * SIZE * thrust, 1), T(-970 / SIZE, -1615 / SIZE));
      // Aus der Kachel klettern: erst ist nur der Kopf da, dann schieben sich Körper und Münze nach.
      const free = smooth(0.01, 0.09, go) * (1 - smooth(0.95, 0.995, back)), coinFree = smooth(0.04, 0.1, go) * (1 - smooth(0.93, 0.98, back));
      const half = 0.68 * w, cx = Math.max(0, Math.floor(x - half)), cy = Math.max(0, Math.floor(y + bob - half)), crop = [cx, cy, Math.max(1, Math.min(innerWidth, Math.ceil(x + half)) - cx), Math.max(1, Math.min(innerHeight, Math.ceil(y + bob + half)) - cy)];
      view3d.place(crop, dpr, quality);
      view3d.draw(world, j.list, j.coin, free > 0.6 ? flameM : S(0), p, [vw, vh, eye, 1.4 * w + 10], [free > 0.99 && coinFree > 0.99 ? 1e6 : 1440 + 500 * coinFree, free > 0.99 ? 1e6 : 925 + 900 * free], crop, face.shown());

      // Lichtschein der Düse und Funken
      const [jx, jy] = project(at(world, [970, 1720, 0])), a = Math.atan2(dy, dx) - Math.PI / 2;
      sparkle.add(jx, jy, w * 0.75, 1, 0.5, 0.2, -0.22 * away - 0.0001);
      due += (dt / 1000) * (25 + 130 * speed) * away;
      for (; due >= 1; due--) {
        const sp = w * (0.5 + Math.random() * 0.7) * long, da = a + (Math.random() - 0.5) * 0.5;
        sparks.push({ x: jx + (Math.random() - 0.5) * w * 0.07, y: jy, vx: -Math.sin(da) * sp + vx * 0.25, vy: Math.cos(da) * sp + vy * 0.25, r: w * (0.004 + Math.random() * 0.009) + 0.5, life: 0, max: 350 + Math.random() * 750, hue: 18 + Math.random() * 30 });
      }
      if (p.caught && !caught) { // Münze gefangen: ein paar goldene Funken
        const [cx, cy] = project(at(world, j.coinAt));
        for (let i = 0; i < 22; i++) { const q = Math.random() * 6.3, v = w * (0.3 + Math.random() * 0.5); sparks.push({ x: cx + Math.cos(q) * w * 0.08, y: cy + Math.sin(q) * w * 0.08, vx: Math.cos(q) * v, vy: Math.sin(q) * v, r: w * (0.003 + Math.random() * 0.006) + 0.5, life: 0, max: 300 + Math.random() * 400, hue: 42 }); }
      }
      caught = p.caught;
    }
    for (let i = sparks.length - 1; i >= 0; i--) {
      const p = sparks[i]; p.life += dt;
      if (p.life >= p.max) { sparks.splice(i, 1); continue; }
      const k = 1 - p.life / p.max, drag = Math.exp(-dt / 500);
      p.vx *= drag; p.vy *= drag; p.x += (p.vx * dt) / 1000; p.y += (p.vy * dt) / 1000;
      const g = 0.35 + (p.hue - 18) / 60; sparkle.add(p.x, p.y, p.r * 3.5 * k + 0.8, 1, g, g * 0.35, k);
    }
    sparkle.flush();

    head.style.opacity = landed ? "" : "0";
    if (t >= 1 && !landed) {
      landed = true; view3d.clear(); head.style.opacity = "";
      landing = tile.animate([{ transform: "scale(1)" }, { transform: "scale(1.22,.86)", offset: 0.2 }, { transform: "scale(.93,1.1)", offset: 0.5 }, { transform: "scale(1.04,.98)", offset: 0.76 }, { transform: "scale(1)" }], { duration: 480, easing: "ease-out" });
    }
    if (!landed || sparks.length) return requestAnimationFrame(frame);
    stage.style.visibility = "";
    landing.finished.catch(() => {}).then(() => done(true));
  };
  stage.style.visibility = "visible"; // zuletzt: scheitert etwas davor, war sie nie zu sehen
  requestAnimationFrame(frame);
});
