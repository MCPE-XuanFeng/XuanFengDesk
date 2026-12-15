/* 玄风桌面版官网 · 交互
   只有两件事：深浅主题切换、命令复制。 */

(function () {
  'use strict';

  var root = document.documentElement;
  var STORE_KEY = 'xf-theme';

  /* ───────── 主题 ───────── */
  function applyTheme(theme) {
    root.setAttribute('data-theme', theme);
    try { localStorage.setItem(STORE_KEY, theme); } catch (e) { /* 隐私模式下写不进去，忽略 */ }
  }

  function currentTheme() {
    return root.getAttribute('data-theme') === 'light' ? 'light' : 'dark';
  }

  // 首次进入：优先用上次的选择，其次跟随系统
  (function initTheme() {
    var saved = null;
    try { saved = localStorage.getItem(STORE_KEY); } catch (e) { /* 忽略 */ }
    if (saved === 'light' || saved === 'dark') {
      root.setAttribute('data-theme', saved);
      return;
    }
    var prefersLight = window.matchMedia && window.matchMedia('(prefers-color-scheme: light)').matches;
    root.setAttribute('data-theme', prefersLight ? 'light' : 'dark');
  })();

  var themeBtn = document.getElementById('themeBtn');
  if (themeBtn) {
    themeBtn.addEventListener('click', function () {
      applyTheme(currentTheme() === 'dark' ? 'light' : 'dark');
    });
  }

  /* ───────── 复制命令 ───────── */
  var copyBtns = document.querySelectorAll('.copy-btn');

  function markDone(btn) {
    var txt = btn.querySelector('.copy-txt');
    if (!txt) return;
    var original = txt.textContent;
    txt.textContent = '已复制';
    btn.classList.add('is-done');
    window.setTimeout(function () {
      txt.textContent = original;
      btn.classList.remove('is-done');
    }, 1600);
  }

  function fallbackCopy(text) {
    var ta = document.createElement('textarea');
    ta.value = text;
    ta.setAttribute('readonly', '');
    ta.style.position = 'fixed';
    ta.style.opacity = '0';
    document.body.appendChild(ta);
    ta.select();
    var ok = false;
    try { ok = document.execCommand('copy'); } catch (e) { ok = false; }
    document.body.removeChild(ta);
    return ok;
  }

  Array.prototype.forEach.call(copyBtns, function (btn) {
    btn.addEventListener('click', function () {
      var target = document.querySelector(btn.getAttribute('data-copy'));
      if (!target) return;
      var text = target.textContent.trim();

      if (navigator.clipboard && window.isSecureContext) {
        navigator.clipboard.writeText(text).then(function () { markDone(btn); }, function () {
          if (fallbackCopy(text)) markDone(btn);
        });
      } else if (fallbackCopy(text)) {
        markDone(btn);
      }
    });
  });
})();
