// GitHub 设备码授权：适配 9 格 OTP 输入（user-code-0..8）+ 选择账号页
// 用法: node gh_device_authorize.js <CODE>   CODE 形如 E498-F70E
const CODE = (process.argv[2] || '').toUpperCase();
const PORT = 9222;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function httpJson(path, method = 'GET') {
  return new Promise((resolve, reject) => {
    const req = require('http').request(
      { host: '127.0.0.1', port: PORT, path, method, headers: { 'Content-Length': 0 } },
      (res) => { let d = ''; res.on('data', (c) => (d += c)); res.on('end', () => { try { resolve(JSON.parse(d)); } catch { resolve({ raw: d }); } }); }
    );
    req.on('error', reject); req.end();
  });
}

(async () => {
  if (!CODE) { console.error('缺少设备码'); process.exit(2); }

  const created = await httpJson('/json/new?about:blank', 'PUT');
  const ws = new WebSocket(created.webSocketDebuggerUrl);
  await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });

  let id = 0; const pending = new Map();
  ws.onmessage = (e) => { const m = JSON.parse(e.data); if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); } };
  const send = (method, params = {}) => new Promise((r) => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
  const ev = async (expr) => {
    const r = await send('Runtime.evaluate', { expression: `(function(){${expr}})()`, returnByValue: true, awaitPromise: true });
    if (r.result?.exceptionDetails) return { __err: r.result.exceptionDetails.text };
    return r.result?.result?.value;
  };

  await send('Page.enable');
  await send('Page.navigate', { url: 'https://github.com/login/device' });
  await sleep(4000);

  let filled = false, authorized = false;

  for (let step = 0; step < 18; step++) {
    const url = (await ev('return location.href;')) || '';
    const text = ((await ev('return (document.body||{}).innerText ? document.body.innerText.slice(0,400) : "";')) || '').replace(/\s+/g, ' ');

    if (/Congratulations|all set|设备已连接|授权成功/i.test(text)) {
      console.log('[done] 授权完成');
      console.log('[page]', text.slice(0, 140));
      ws.close();
      process.exit(0);
    }
    if (/\/login\?/.test(url)) { console.error('[fail] 未登录', url); ws.close(); process.exit(5); }
    if (/\/device\/failure/.test(url)) { console.error('[fail] 设备码无效或被拒:', url); ws.close(); process.exit(6); }

    if (/select_account/.test(url)) {
      const r = await ev(`const b=[...document.querySelectorAll('button,input[type=submit]')].find(x=>/continue|继续/i.test(x.innerText||x.value||'')); if(!b) return {ok:false}; b.click(); return {ok:true};`);
      console.log('[select_account] 点击 Continue:', JSON.stringify(r));
      await sleep(3500);
      continue;
    }

    // 9 格输入
    const hasBox = await ev(`return !!document.querySelector('#user-code-0');`);
    if (hasBox && !filled) {
      await ev(`const b=document.querySelector('#user-code-0'); b.focus(); b.click(); return true;`);
      await send('Input.insertText', { text: CODE.replace('-', '') });
      await sleep(800);

      let joined = await ev(`return [...document.querySelectorAll('input[id^="user-code-"]')].map(i=>i.value).join('');`);
      if ((joined || '').replace(/-/g, '') !== CODE.replace('-', '')) {
        // 逐格兜底：按 XXXX-XXXX 的位置填
        const r = await ev(`
          const chars = ${JSON.stringify(CODE)}.split('');
          const boxes = [...document.querySelectorAll('input[id^="user-code-"]')];
          let n = 0;
          for (let i = 0; i < boxes.length && i < chars.length; i++) {
            if (chars[i] === '-') continue;
            boxes[i].value = chars[i];
            boxes[i].dispatchEvent(new Event('input', { bubbles: true }));
            boxes[i].dispatchEvent(new Event('change', { bubbles: true }));
            n++;
          }
          return { ok: n > 0, n };
        `);
        console.log('[fill-fallback]', JSON.stringify(r));
        await sleep(600);
        joined = await ev(`return [...document.querySelectorAll('input[id^="user-code-"]')].map(i=>i.value).join('');`);
      }
      console.log('[fill] 当前输入框内容 =', JSON.stringify(joined));
      filled = true;

      const submit = await ev(`
        const b = [...document.querySelectorAll('button[type=submit], input[type=submit]')]
          .find(x => /continue|继续/i.test((x.innerText||x.value||'')));
        if (!b) return { ok:false };
        b.click(); return { ok:true, text:(b.innerText||b.value||'').trim() };
      `);
      console.log('[submit]', JSON.stringify(submit));
      await sleep(4500);
      continue;
    }

    const authBtn = await ev(`
      const b = [...document.querySelectorAll('button, input[type=submit]')]
        .find(x => /authorize|授权/i.test((x.innerText||x.value||'')));
      if (!b) return { ok:false, btnTexts: [...document.querySelectorAll('button')].map(x=>(x.innerText||'').trim()).filter(Boolean).slice(0,6) };
      b.click(); return { ok:true, clicked:(b.innerText||b.value||'').trim() };
    `);
    if (authBtn && authBtn.ok) {
      console.log('[authorize]', JSON.stringify(authBtn));
      authorized = true;
      await sleep(4500);
      continue;
    }

    console.log(`[wait ${step}] url=${url} info=${JSON.stringify(authBtn).slice(0,140)}`);
    await sleep(2000);
  }

  console.error('[fail] 流程未完成 filled=' + filled + ' authorized=' + authorized);
  console.error('url =', await ev('return location.href;'));
  console.error('text=', ((await ev('return (document.body||{}).innerText ? document.body.innerText.replace(/\\s+/g," ").slice(0,240) : "";')) || ''));
  ws.close();
  process.exit(9);
})().catch((e) => { console.error('[error]', e.message); process.exit(1); });
