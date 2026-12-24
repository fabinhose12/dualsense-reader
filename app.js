const SERVER = 'ws://127.0.0.1:8181';
const RETRY_MS = 1500;
const STICK_TRAVEL = 24;
const REST = {
  Connection: null, RawLX: 128, RawLY: 128, RawRX: 128, RawRY: 128,
  CalibratedLX: 0, CalibratedLY: 0, CalibratedRX: 0, CalibratedRY: 0,
  L2: 0, R2: 0, DPad: 8, Touches: [],
};
const STATUS = {
  connecting: ['Conectando ao leitor', ''],
  reconnecting: ['Reconectando ao leitor', 'Confira se o programa está aberto.'],
  waiting: ['Controle desconectado', 'Ligue o DualSense por USB ou Bluetooth.'],
  usb: ['Conectado por USB', ''],
  bluetooth: ['Conectado por Bluetooth', ''],
  demo: ['Simulação', 'Dados de teste, sem controle.'],
};

const $ = (id) => document.getElementById(id);
const keys = [...document.querySelectorAll('[data-key]')];
const touches = [...document.querySelectorAll('.touch')];
const deadRings = [...document.querySelectorAll('.dead')];
const slider = $('sliderDeadzone');
const number = new Intl.NumberFormat('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2, signDisplay: 'negative' });

let socket;
let latest = null;
let lastSlide = -Infinity;

function setStatus(name) {
  if (document.body.dataset.status === name) return;
  document.body.dataset.status = name;
  [$('statusText').textContent, $('statusHint').textContent] = STATUS[name];
  const hasReader = name !== 'connecting' && name !== 'reconnecting';
  slider.disabled = $('btnReset').disabled = !hasReader;
  $('btnCalibrate').disabled = !hasReader || name === 'waiting';
}

function show(state) {
  // Um desenho por quadro, sempre com o estado mais recente.
  if (!latest) requestAnimationFrame(() => { render(latest); latest = null; });
  latest = state;
}

function render(s) {
  const pressed = {
    ...s,
    Up: [7, 0, 1].includes(s.DPad),
    Right: [1, 2, 3].includes(s.DPad),
    Down: [3, 4, 5].includes(s.DPad),
    Left: [5, 6, 7].includes(s.DPad),
  };
  for (const el of keys) el.classList.toggle('on', Boolean(pressed[el.dataset.key]));

  for (const side of ['L', 'R']) {
    const x = s[`Calibrated${side}X`], y = s[`Calibrated${side}Y`], pull = s[`${side}2`];
    $(`stick${side}`).style.transform = `translate(${x * STICK_TRAVEL}px, ${y * STICK_TRAVEL}px)`;
    move($(`point${side}`), x * 50, y * 50);
    move($(`raw${side}`), (s[`Raw${side}X`] - 128) / 128 * 50, (s[`Raw${side}Y`] - 128) / 128 * 50);
    $(`val${side}X`).textContent = number.format(x);
    $(`val${side}Y`).textContent = number.format(y);

    $(`val${side}2`).textContent = `${pull}%`;
    $(`bar${side}2`).style.transform = `scaleX(${pull / 100})`;
    const trigger = document.querySelector(`[data-trigger="${side}2"]`);
    trigger.style.transform = `translateY(${pull * 0.1}px)`;
    trigger.querySelector('.travel').style.transform = `scaleY(${pull / 100})`;
  }

  touches.forEach((el, i) => {
    const finger = s.Touches[i];
    el.classList.toggle('on', Boolean(finger));
    if (!finger) return;
    // O touchpad estreita embaixo, então a largura útil acompanha a altura.
    const half = 176 - finger.Y * 19;
    move(el, 500 + (finger.X * 2 - 1) * half, 129 + finger.Y * 172);
  });

  if (s.Deadzone !== undefined) {
    deadRings.forEach((ring) => ring.setAttribute('r', s.Deadzone / 2));
    // Não puxa o controle da mão de quem está arrastando.
    if (performance.now() - lastSlide > 400) {
      slider.value = s.Deadzone;
      $('lblDeadzone').textContent = `${s.Deadzone}%`;
    }
  }
}

function move(el, x, y) {
  el.setAttribute('cx', x);
  el.setAttribute('cy', y);
}

function connect() {
  socket = new WebSocket(SERVER);
  socket.onmessage = (event) => {
    const state = JSON.parse(event.data);
    setStatus(state.Connection ?? 'waiting');
    show(state);
  };
  socket.onclose = () => {
    setStatus('reconnecting');
    show(REST);
    setTimeout(connect, RETRY_MS);
  };
}

let send = (message) => {
  if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify(message));
};

$('btnCalibrate').addEventListener('click', () => send({ action: 'calibrateCenter' }));
$('btnReset').addEventListener('click', () => {
  lastSlide = -Infinity;
  send({ action: 'resetCalibration' });
});
slider.addEventListener('input', () => {
  lastSlide = performance.now();
  $('lblDeadzone').textContent = `${slider.value}%`;
  send({ action: 'setDeadzone', value: slider.valueAsNumber });
});

// index.html?demo mostra a tela com dados simulados, sem leitor nem controle.
function startDemo() {
  const sequence = ['Cross', 'Circle', 'Triangle', 'Square', 'L1', 'R1', 'Create', 'Options', 'PS', 'Mute', 'L3', 'R3', 'Touchpad'];
  let deadzone = 10;
  send = ({ action, value }) => {
    if (action === 'setDeadzone') deadzone = value;
    if (action === 'resetCalibration') deadzone = 10;
  };
  setStatus('demo');
  setInterval(() => {
    const t = performance.now() / 1000;
    const wave = (speed, phase = 0) => Math.sin(t * speed + phase);
    const raw = { LX: wave(1.3), LY: wave(1.3, 1.6), RX: wave(0.9, 2) * 0.7, RY: wave(1.7) * 0.7 };
    const state = { ...REST, Deadzone: deadzone, L2: Math.round(50 + 50 * wave(1.1)), R2: Math.round(50 + 50 * wave(1.1, 2.4)) };
    for (const side of ['L', 'R']) {
      const x = raw[`${side}X`], y = raw[`${side}Y`], size = Math.hypot(x, y), dead = deadzone / 100;
      const scale = size <= dead ? 0 : Math.min(1, (size - dead) / (1 - dead)) / size;
      Object.assign(state, {
        [`Raw${side}X`]: 128 + x * 127, [`Raw${side}Y`]: 128 + y * 127,
        [`Calibrated${side}X`]: x * scale, [`Calibrated${side}Y`]: y * scale,
      });
    }
    state[sequence[Math.floor(t / 0.7) % sequence.length]] = true;
    state.DPad = Math.floor(t / 0.5) % 9;
    state.Touches = [{ X: 0.5 + wave(0.8) * 0.38, Y: 0.5 + wave(1.6) * 0.3 }];
    show(state);
  }, 16);
}

if (new URLSearchParams(location.search).has('demo')) startDemo();
else connect();
