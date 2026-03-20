// ── state ─────────────────────────────────────────────────────────────────────
const SESSION_KEY = 'canvas_session_id';
let sessionId = localStorage.getItem(SESSION_KEY);
let username = '';
let canvasSize = 1;
let filledCount = 0;
let ws = null;
let placing = false;   // debounce: block double-clicks while request is in flight

// ── DOM ───────────────────────────────────────────────────────────────────────
const usernameEl   = document.getElementById('username');
const colorOptions = document.getElementById('color-options');
const statusEl     = document.getElementById('status');
const canvasDimEl  = document.getElementById('canvas-dim');
const filledEl     = document.getElementById('filled-count');
const canvasEl     = document.getElementById('canvas');
const ctx          = canvasEl.getContext('2d');

// ── canvas rendering ──────────────────────────────────────────────────────────
function resizeCanvas(size) {
  canvasSize = size;
  canvasEl.width  = size;
  canvasEl.height = size;
  canvasDimEl.textContent = `${size} × ${size}`;
}

function drawPixel(x, y, color) {
  ctx.fillStyle = color;
  ctx.fillRect(x, y, 1, 1);
}

function paintSnapshot(pixels) {
  filledCount = 0;
  ctx.clearRect(0, 0, canvasEl.width, canvasEl.height);
  for (const [key, color] of Object.entries(pixels)) {
    const [x, y] = key.split(',').map(Number);
    drawPixel(x, y, color);
    filledCount++;
  }
  filledEl.textContent = filledCount;
}

// ── color buttons ─────────────────────────────────────────────────────────────
function randomColor() {
  return '#' + Math.floor(Math.random() * 0xffffff).toString(16).padStart(6, '0');
}

function renderColorButtons() {
  const colors = [randomColor(), randomColor(), randomColor()];
  colorOptions.innerHTML = '';
  for (const color of colors) {
    const btn = document.createElement('button');
    btn.className = 'color-btn';
    btn.style.background = color;
    btn.textContent = color.toUpperCase();
    btn.addEventListener('click', () => placePixel(color));
    colorOptions.appendChild(btn);
  }
}

// ── place pixel ───────────────────────────────────────────────────────────────
async function placePixel(color) {
  if (placing) return;
  placing = true;
  setStatus('Placing…');

  try {
    const res = await fetch('/api/v1/pixels', {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'X-Session-Id': sessionId
      },
      body: JSON.stringify({ color })
    });

    if (!res.ok) {
      const body = await res.json().catch(() => ({}));
      throw new Error(body.detail ?? `HTTP ${res.status}`);
    }

    setStatus('');
    renderColorButtons();
  } catch (err) {
    setStatus(`Error: ${err.message}`);
  } finally {
    placing = false;
  }
}

function setStatus(msg) {
  statusEl.textContent = msg;
}

// ── WebSocket ─────────────────────────────────────────────────────────────────
function connectWs() {
  const proto = location.protocol === 'https:' ? 'wss' : 'ws';
  const url   = `${proto}://${location.host}/ws?sessionId=${encodeURIComponent(sessionId)}`;

  ws = new WebSocket(url);

  ws.addEventListener('open', () => setStatus(''));

  ws.addEventListener('message', (ev) => {
    let msg;
    try { msg = JSON.parse(ev.data); } catch { return; }

    switch (msg.type) {
      case 'init': {
        const { size, pixels, username: u, sessionId: sid } = msg.data;
        resizeCanvas(size);
        paintSnapshot(pixels);
        username = u;
        sessionId = sid;
        usernameEl.textContent = username;
        break;
      }
      case 'pixel': {
        const { x, y, color } = msg.data;
        drawPixel(x, y, color);
        filledCount++;
        filledEl.textContent = filledCount;
        break;
      }
      case 'resize': {
        const { newSize } = msg.data;
        // Keep existing pixels; enlarge the drawing surface
        const imageData = ctx.getImageData(0, 0, canvasEl.width, canvasEl.height);
        resizeCanvas(newSize);
        ctx.putImageData(imageData, 0, 0);
        filledCount = 0;   // new border starts empty
        filledEl.textContent = filledCount;
        break;
      }
    }
  });

  ws.addEventListener('close', () => {
    setStatus('Reconnecting…');
    setTimeout(connectWs, 2000);
  });

  ws.addEventListener('error', () => ws.close());
}

// ── session bootstrap ─────────────────────────────────────────────────────────
async function bootstrap() {
  try {
    const res = await fetch('/api/v1/sessions', {
      method: 'POST',
      headers: Object.assign(
        { 'Content-Type': 'application/json' },
        sessionId ? { 'X-Session-Id': sessionId } : {}
      )
    });

    if (!res.ok) throw new Error(`Session init failed: HTTP ${res.status}`);

    const data = await res.json();
    sessionId = data.sessionId;
    username  = data.username;

    localStorage.setItem(SESSION_KEY, sessionId);
    usernameEl.textContent = username;

    renderColorButtons();
    connectWs();
  } catch (err) {
    setStatus(`Boot error: ${err.message}. Retrying…`);
    setTimeout(bootstrap, 3000);
  }
}

bootstrap();
