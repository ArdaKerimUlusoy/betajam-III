// Kartopu Yarışı — telefon kumandası relay sunucusu
//
//   node server.js            → yerelde çalışır + otomatik HTTPS tüneli açar (telefon için gerekli)
//   node server.js --no-tunnel → sadece yerel (sunucu internete konunca: Render vb.)
//
// Akış: Oyun  ws(s)://.../ws?role=game          → sunucu ona 4 haneli kod verir
//       Telefon ws(s)://.../ws?role=phone&code=1234 → telefonun verileri o oyuna aktarılır
// Telefon sayfası (public/index.html) da bu sunucudan servis edilir.

const http = require("http");
const fs = require("fs");
const path = require("path");
const { WebSocketServer } = require("ws");

const PORT = Number(process.env.PORT) || 8080;
const USE_TUNNEL = !process.argv.includes("--no-tunnel") && !process.env.PORT;

let publicUrl = process.env.PUBLIC_URL || ""; // tünel açılınca dolar
const VERSION = 7; // 7: oyun kendi telefonuna titreşim/ipucu yollar · 3: host diğer telefonları doğrudan izler · 4: QR ancak tünel bağlanınca verilir
const IDLE_EXIT_MIN = 20; // hiç oyun bağlı değilse bu kadar dakika sonra kapan (oyun gerekince yine açar)

// ---------------- HTTP: telefon sayfası ----------------
const PUBLIC_DIR = path.join(__dirname, "public");
const TYPES = { ".html": "text/html; charset=utf-8", ".js": "text/javascript", ".css": "text/css", ".png": "image/png", ".ttf": "font/ttf" };

const server = http.createServer((req, res) => {
  let urlPath = decodeURIComponent((req.url || "/").split("?")[0]);
  if (urlPath === "/") urlPath = "/index.html";
  const file = path.normalize(path.join(PUBLIC_DIR, urlPath));
  if (!file.startsWith(PUBLIC_DIR)) { res.writeHead(403); return res.end(); }
  fs.readFile(file, (err, data) => {
    if (err) { res.writeHead(404); return res.end("Bulunamadı"); }
    res.writeHead(200, { "Content-Type": TYPES[path.extname(file)] || "application/octet-stream", "Cache-Control": "no-store" });
    res.end(data);
  });
});

// ---------------- WebSocket relay ----------------
const rooms = new Map(); // code -> { game, phone, watchers:Set }
const wss = new WebSocketServer({ server, path: "/ws" });

function newCode() {
  for (let i = 0; i < 1000; i++) {
    const c = String(Math.floor(1000 + Math.random() * 9000));
    if (!rooms.has(c)) return c;
  }
  throw new Error("Boş kod kalmadı");
}

// QR kodu satır satır "0101..." dizisi olarak üret (oyun bunu kendisi çizer).
function qrRows(text) {
  const QRCode = require("qrcode-terminal/vendor/QRCode");
  const QRErrorCorrectLevel = require("qrcode-terminal/vendor/QRCode/QRErrorCorrectLevel");
  const qr = new QRCode(-1, QRErrorCorrectLevel.M);
  qr.addData(text);
  qr.make();
  const n = qr.getModuleCount();
  const rows = [];
  for (let r = 0; r < n; r++) {
    let line = "";
    for (let c = 0; c < n; c++) line += qr.isDark(r, c) ? "1" : "0";
    rows.push(line);
  }
  return rows;
}

// Oyuna giden kod mesajı: telefon adresi kodu içerir, QR okutunca kod hazır gelir.
function codeMessage(code) {
  const msg = { type: "code", code, url: publicUrl, phoneUrl: "", qr: [], version: VERSION };
  if (publicUrl) {
    msg.phoneUrl = `${publicUrl}/?code=${code}`;
    try { msg.qr = qrRows(msg.phoneUrl); } catch (e) { log("QR üretilemedi: " + e.message); }
  }
  return msg;
}

function send(ws, obj) {
  if (ws && ws.readyState === ws.OPEN) ws.send(JSON.stringify(obj));
}

wss.on("connection", (ws, req) => {
  const q = new URL(req.url, "http://x").searchParams;
  const role = q.get("role");
  ws.isAlive = true;
  ws.on("pong", () => (ws.isAlive = true));

  if (role === "game") {
    const code = newCode();
    rooms.set(code, { game: ws, phone: null, watchers: new Set() });
    send(ws, codeMessage(code));
    log(`Oyun bağlandı → kod ${code}`);
    ws.watching = new Set();

    // Host, diğer oyuncuların telefonlarını izlemek ister: telefon verisi oyuncunun kendi bilgisayarını
    // (tünel + Unity Relay turu) beklemeden doğrudan host'a da gelir → gecikme büyük ölçüde düşer.
    ws.on("message", (data) => {
      let m;
      try { m = JSON.parse(data.toString()); } catch { return; }
      if (m.type === "watch" && typeof m.code === "string") {
        const target = rooms.get(m.code);
        if (!target || m.code === code) return;
        target.watchers.add(ws);
        ws.watching.add(m.code);
        send(ws, { type: "phone", code: m.code, connected: !!target.phone });
        log(`Kod ${code} → kod ${m.code} telefonunu izliyor`);
      } else if (m.type === "unwatch" && typeof m.code === "string") {
        const target = rooms.get(m.code);
        if (target) target.watchers.delete(ws);
        ws.watching.delete(m.code);
      } else if (m.type === "buzz" || m.type === "hint") {
        // Oyun → kendi telefonu: titreşim deseni ya da kısa yazı (yutulunca "SALLA!" gibi)
        const room = rooms.get(code);
        if (!room || !room.phone) return;
        if (m.type === "buzz") {
          const p = Array.isArray(m.p) ? m.p.slice(0, 12).map((n) => Math.max(0, Math.min(1000, +n || 0))) : [60];
          send(room.phone, { type: "buzz", p });
        } else {
          send(room.phone, {
            type: "hint",
            text: typeof m.text === "string" ? m.text.slice(0, 40) : "",
            ms: Math.max(0, Math.min(10000, +m.ms || 0)),
            color: typeof m.color === "string" && /^#[0-9a-fA-F]{6}$/.test(m.color) ? m.color : "#ffffff",
          });
        }
      }
    });

    ws.on("close", () => {
      const room = rooms.get(code);
      if (room && room.phone) send(room.phone, { type: "gameLeft" }), room.phone.close();
      for (const w of ws.watching) { const r = rooms.get(w); if (r) r.watchers.delete(ws); }
      rooms.delete(code);
      log(`Oyun ayrıldı (kod ${code})`);
    });
    return;
  }

  if (role === "phone") {
    const code = (q.get("code") || "").trim();
    const room = rooms.get(code);
    if (!room) {
      send(ws, { type: "error", message: "Bu kodla açık bir oyun yok." });
      return ws.close();
    }
    if (room.phone) room.phone.close(); // aynı koda yeni telefon gelirse eskisi düşer
    room.phone = ws;
    send(ws, { type: "ok", code });
    send(room.game, { type: "phone", connected: true });
    for (const w of room.watchers) send(w, { type: "phone", code, connected: true });
    log(`Telefon bağlandı → kod ${code}`);

    ws.on("message", (data) => {
      // Telefonun girdisini olduğu gibi oyuna ilet.
      const text = data.toString();
      if (room.game.readyState === room.game.OPEN) room.game.send(text);
      // İzleyen host'a kodla birlikte ilet.
      if (room.watchers.size) {
        const tagged = text.startsWith("{") ? `{"code":"${code}",` + text.slice(1) : text;
        for (const w of room.watchers) if (w.readyState === w.OPEN) w.send(tagged);
      }
    });
    ws.on("close", () => {
      if (room.phone === ws) {
        room.phone = null;
        send(room.game, { type: "phone", connected: false });
        for (const w of room.watchers) send(w, { type: "phone", code, connected: false });
        log(`Telefon ayrıldı (kod ${code})`);
      }
    });
    return;
  }

  ws.close();
});

// Kopan bağlantıları temizle
setInterval(() => {
  for (const ws of wss.clients) {
    if (!ws.isAlive) { ws.terminate(); continue; }
    ws.isAlive = false;
    ws.ping();
  }
}, 10000);

function log(msg) {
  console.log(`[${new Date().toLocaleTimeString("tr-TR")}] ${msg}`);
}

// Boştayken kendini kapat (oyun tarafından arka planda açıldığı için açık unutulmasın).
let idleSince = Date.now();
setInterval(() => {
  const anyGame = [...rooms.values()].some((r) => r.game && r.game.readyState === r.game.OPEN);
  if (anyGame) idleSince = Date.now();
  else if (USE_TUNNEL && Date.now() - idleSince > IDLE_EXIT_MIN * 60000) {
    log(`${IDLE_EXIT_MIN} dakikadır bağlı oyun yok, kapanıyorum.`);
    process.exit(0);
  }
}, 30000);

// ---------------- Başlat ----------------
server.on("error", (e) => {
  if (e.code === "EADDRINUSE") {
    log(`Port ${PORT} kullanımda: kumanda sunucusu zaten açık. Bu kopya kapanıyor.`);
    process.exit(0);
  }
  throw e;
});
wss.on("error", () => {}); // aynı hata WebSocketServer'dan da gelir; yukarıda ele alındı

server.listen(PORT, async () => {
  log(`Kumanda sunucusu çalışıyor: http://localhost:${PORT}`);
  log(`Bu PC'deki oyun için adres: ws://localhost:${PORT}/ws`);
  if (USE_TUNNEL) await startTunnel();
});

// Bilgisayarda kurulu cloudflared'ı bul (winget ile kurulmuş olabilir).
function findSystemCloudflared() {
  const { spawnSync } = require("child_process");
  const candidates = [];
  try {
    const r = spawnSync(process.platform === "win32" ? "where" : "which", ["cloudflared"], { encoding: "utf8" });
    if (r.status === 0) candidates.push(...r.stdout.split(/\r?\n/).filter(Boolean));
  } catch {}
  if (process.platform === "win32") {
    for (const base of [process.env["ProgramFiles(x86)"], process.env.ProgramFiles, process.env.LOCALAPPDATA])
      if (base) candidates.push(path.join(base, "cloudflared", "cloudflared.exe"));
  }
  return candidates.find((c) => fs.existsSync(c));
}

// cloudflared'ı bu klasöre kendimiz indir (paketin kendi kurucusu Windows'ta antivirüse takılabiliyor).
const LOCAL_CF = path.join(__dirname, "bin", process.platform === "win32" ? "cloudflared.exe" : "cloudflared");

function download(url, dest, redirects = 0) {
  const https = require("https");
  return new Promise((resolve, reject) => {
    https.get(url, { headers: { "User-Agent": "kartopu" } }, (res) => {
      if ([301, 302, 303, 307, 308].includes(res.statusCode) && res.headers.location && redirects < 8) {
        res.resume();
        return resolve(download(new URL(res.headers.location, url).toString(), dest, redirects + 1));
      }
      if (res.statusCode !== 200) { res.resume(); return reject(new Error("HTTP " + res.statusCode)); }
      const out = fs.createWriteStream(dest);
      res.pipe(out);
      out.on("finish", () => out.close(resolve));
      out.on("error", reject);
    }).on("error", reject);
  });
}

async function ensureLocalCloudflared() {
  if (fs.existsSync(LOCAL_CF)) return LOCAL_CF;
  const file = { "win32-x64": "cloudflared-windows-amd64.exe", "win32-ia32": "cloudflared-windows-386.exe",
                 "linux-x64": "cloudflared-linux-amd64", "linux-arm64": "cloudflared-linux-arm64" }[`${process.platform}-${process.arch}`];
  if (!file) throw new Error("Bu platform için otomatik indirme yok; cloudflared'ı elle kur.");
  fs.mkdirSync(path.dirname(LOCAL_CF), { recursive: true });
  const tmp = LOCAL_CF + ".indiriliyor";
  log("cloudflared indiriliyor (ilk sefer, ~30 sn)...");
  await download(`https://github.com/cloudflare/cloudflared/releases/latest/download/${file}`, tmp);
  for (let i = 0; i < 20; i++) {          // antivirüs taramayı bitirene kadar tekrar dene
    try { fs.renameSync(tmp, LOCAL_CF); break; }
    catch (e) { if (i === 19) throw e; await new Promise((r) => setTimeout(r, 1000)); }
  }
  if (process.platform !== "win32") fs.chmodSync(LOCAL_CF, 0o755);
  return LOCAL_CF;
}

async function startTunnel() {
  try {
    const cf = require("cloudflared");
    const { Tunnel } = cf;
    const exe = findSystemCloudflared() || (await ensureLocalCloudflared());
    cf.use(exe);
    log("cloudflared: " + exe);
    // http2 (TCP 443): QUIC/UDP bazı ağlarda ve antivirüslerde engelleniyor; o zaman tünel geç ya da hiç bağlanmıyor
    // ve telefonda "Error 1033" çıkıyor. http2 her yerde çalışır.
    const tunnel = Tunnel.quick(`http://localhost:${PORT}`, { "--protocol": "http2", "--no-autoupdate": true });
    // Teşhis için cloudflared'ın önemli satırlarını günlüğe yaz.
    const cfLog = (text) => {
      for (const line of text.split(/\r?\n/))
        if (/ERR|WRN|Registered tunnel connection|protocol/i.test(line)) log("[cloudflared] " + line.replace(/^\S+\s+/, "").slice(0, 160));
    };
    tunnel.on("stderr", cfLog);
    tunnel.on("stdout", cfLog);
    tunnel.on("error", (e) => log("Tünel hatası: " + e.message));
    tunnel.on("exit", (code) => log("Tünel kapandı (" + code + ")"));
    // Adres hemen gelir ama Cloudflare tüneli birkaç saniye sonra kaydeder. Bu arada QR okutulursa
    // telefonda "Error 1033" çıkar. Bu yüzden adresi ancak tünel gerçekten bağlanınca duyuruyoruz.
    // "Registered tunnel connection" satırını kendimiz yakalıyoruz (kütüphanenin kalıbı bazı cloudflared
    // sürümlerinde tutmuyor, o zaman boşuna 30 sn beklenir).
    const connected = new Promise((resolve) => {
      tunnel.once("connected", resolve);
      const watch = (text) => { if (/Registered tunnel connection/i.test(text)) resolve(); };
      tunnel.on("stderr", watch);
      tunnel.on("stdout", watch);
    });
    const url = await new Promise((resolve) => tunnel.once("url", resolve));
    log("Tünel adresi alındı, Cloudflare'e bağlanması bekleniyor...");
    const ok = await Promise.race([connected.then(() => true), new Promise((r) => setTimeout(() => r(false), 20000))]);
    if (!ok) log("Tünel 20 sn içinde bağlantı bildirmedi; yine de deneniyor.");
    await new Promise((r) => setTimeout(r, 1500)); // adresin Cloudflare'de yayılması için kısa pay
    publicUrl = url;
    log("Tünel hazır: " + publicUrl);

    console.log("\n==============================================================");
    console.log(" Oyun ekranında QR kod çıkacak; telefonla onu okutun.");
    console.log(" Telefon sayfası:");
    console.log(" " + publicUrl);
    console.log("==============================================================");
    console.log(" Başka PC'lerdeki oyunlar için kumanda sunucusu adresi:");
    console.log(" " + publicUrl.replace(/^https/, "wss") + "/ws");
    console.log("==============================================================\n");

    // Zaten bağlı oyunlara adresi bildir.
    for (const [code, room] of rooms) send(room.game, codeMessage(code));

    const shutdown = () => { tunnel.stop(); process.exit(0); };
    process.on("SIGINT", shutdown);
    process.on("SIGTERM", shutdown);
  } catch (e) {
    log("Tünel açılamadı: " + e.message);
    console.log("\n  Olmazsa elle kur: winget install --id Cloudflare.cloudflared  (sonra oyunu yeniden başlat)\n");
    log("(Telefon aynı Wi-Fi'da olsa bile jiroskop için HTTPS gerekir; tünel olmadan telefon çalışmaz.)");
  }
}
