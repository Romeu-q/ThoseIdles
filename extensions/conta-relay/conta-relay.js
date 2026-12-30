// ThoseIdles — repasse para o RESUMO das contas (só do app).
// Com a página do jogo aberta, o servidor já manda a ela o estado da conta ("welcome", "estado") e os
// eventos da caça ("batalha"). Este script entrega ao app uma CÓPIA dessas mensagens, para o app
// somar abates, XP/h, ouro/h, capturas e shinies das quatro contas num lugar só. Não lê nada além disso
// e nada vai para outro site. A única coisa que ele pede ao jogo é o ranking mensal do PvP ("pvp.mensal", só
// leitura), quando o app chama __tiRelayPvp (no máximo a cada 10 min).
(() => {
  'use strict';
  if (window.top !== window || window.__tiRelay || !window.chrome?.webview) return;
  if (!/(^|\.)pokeidle\.io$/.test(location.hostname) && location.hostname !== 'localhost') return;
  window.__tiRelay = true;

  const TIPOS = /"t":"(batalha|estado|welcome|pvpMensal)"/;
  let doJogo = null;
  window.__tiRelayPvp = () => {
    // Com a tela do ranking aberta não pede: a resposta trocaria a página que a pessoa está vendo.
    if (!doJogo || doJogo.readyState !== 1 || document.querySelector('#pvpm-corpo')) return false;
    doJogo.send(JSON.stringify({ t: 'pvp.mensal', pagina: 0 }));
    return true;
  };
  const Original = window.WebSocket;
  window.WebSocket = new Proxy(Original, {
    construct(target, args) {
      const ws = Reflect.construct(target, args);
      try {
        if (new URL(String(args[0]), location.href).host === location.host) {
          doJogo = ws;
          ws.addEventListener('message', ev => {
            const d = ev.data;
            if (typeof d !== 'string' || !TIPOS.test(d.slice(0, 200))) return;
            try { window.chrome.webview.postMessage('J' + d); } catch { }
          });
        }
      } catch { }
      return ws;
    },
  });
})();
