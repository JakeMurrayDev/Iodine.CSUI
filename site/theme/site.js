// Iodine.CSUI documentation: theme choice, copy buttons, the narrow-screen menu and the
// "on this page" highlight. No dependencies, no requests; works from file://.
(function () {
  'use strict';

  var root = document.documentElement;
  var announcer = document.getElementById('announce');

  function announce(message) {
    if (!announcer) return;
    announcer.textContent = '';
    window.setTimeout(function () { announcer.textContent = message; }, 30);
  }

  // ------------------------------------------------------------ theme

  var KEY = 'iodine-docs-theme';
  var themeButtons = Array.prototype.slice.call(document.querySelectorAll('[data-theme-choice]'));

  function storedTheme() {
    try { return localStorage.getItem(KEY) || 'system'; } catch (e) { return 'system'; }
  }

  function applyTheme(choice) {
    if (choice === 'light' || choice === 'dark') root.setAttribute('data-theme', choice);
    else root.removeAttribute('data-theme');
    themeButtons.forEach(function (b) {
      b.setAttribute('aria-pressed', String(b.getAttribute('data-theme-choice') === choice));
    });
  }

  themeButtons.forEach(function (b) {
    b.addEventListener('click', function () {
      var choice = b.getAttribute('data-theme-choice');
      try {
        if (choice === 'system') localStorage.removeItem(KEY);
        else localStorage.setItem(KEY, choice);
      } catch (e) { /* storage may be off: the choice lasts for this page */ }
      applyTheme(choice);
    });
  });
  applyTheme(storedTheme());

  // ------------------------------------------------------------ copy buttons

  // The older way, for pages opened from a file, where the clipboard API is not offered.
  function copyByCommand(text) {
    var area = document.createElement('textarea');
    area.value = text;
    area.setAttribute('readonly', '');
    area.style.position = 'fixed';
    area.style.opacity = '0';
    document.body.appendChild(area);
    area.select();
    var ok = false;
    try { ok = document.execCommand('copy'); } catch (e) { ok = false; }
    document.body.removeChild(area);
    return ok;
  }

  function copyText(text) {
    var failed = function () {
      if (!copyByCommand(text)) throw new Error('copy failed');
    };
    if (navigator.clipboard && window.isSecureContext) return navigator.clipboard.writeText(text).catch(failed);
    return new Promise(function (resolve) { failed(); resolve(); });
  }

  function settle(button, label, delay) {
    button.textContent = label;
    window.clearTimeout(button._reset);
    button._reset = window.setTimeout(function () {
      button.textContent = 'Copy';
      button.removeAttribute('data-done');
    }, delay);
  }

  Array.prototype.forEach.call(document.querySelectorAll('.copy'), function (button) {
    button.hidden = false;
    button.addEventListener('click', function () {
      var code = button.parentNode.querySelector('pre code');
      if (!code) return;
      copyText(code.textContent).then(function () {
        button.setAttribute('data-done', '');
        settle(button, 'Copied', 1600);
        announce('Code copied');
      }, function () {
        // No clipboard here: select the code, so the keyboard's copy takes it.
        var range = document.createRange();
        range.selectNodeContents(code);
        var selection = window.getSelection();
        selection.removeAllRanges();
        selection.addRange(range);
        settle(button, 'Selected', 2400);
        announce('Copying is not available here. The code is selected, ready to copy.');
      });
    });
  });

  // ------------------------------------------------------------ the narrow-screen menu

  var menuButton = document.querySelector('.menu-button');
  var nav = document.getElementById('site-nav');

  function setMenu(open) {
    document.body.classList.toggle('nav-open', open);
    menuButton.setAttribute('aria-expanded', String(open));
    menuButton.textContent = open ? 'Close' : 'Menu';
  }

  if (menuButton && nav) {
    menuButton.addEventListener('click', function () {
      var open = menuButton.getAttribute('aria-expanded') !== 'true';
      setMenu(open);
      if (open) {
        var current = nav.querySelector('[aria-current="page"]') || nav.querySelector('a');
        if (current) current.focus();
      }
    });
    nav.addEventListener('click', function (e) {
      if (e.target.closest && e.target.closest('a')) setMenu(false);
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && document.body.classList.contains('nav-open')) {
        setMenu(false);
        menuButton.focus();
      }
    });
    window.matchMedia('(min-width: 56.01rem)').addEventListener('change', function (m) {
      if (m.matches) setMenu(false);
    });
  }

  // ------------------------------------------------------------ "on this page"

  var tocLinks = Array.prototype.slice.call(document.querySelectorAll('.toc a[href^="#"]'));
  if (tocLinks.length) {
    var byId = {};
    tocLinks.forEach(function (a) { byId[decodeURIComponent(a.getAttribute('href').slice(1))] = a; });
    var headings = Array.prototype.slice.call(document.querySelectorAll('.doc h2[id], .doc h3[id]'))
      .filter(function (h) { return byId[h.id]; });
    var marked = null;

    // The section being read is the last one whose heading has passed a line a quarter of the way
    // down the view. At the end of the page, where a short last section can never reach that line,
    // it is the last heading in view.
    function mark() {
      var view = window.innerHeight;
      var line = (parseFloat(getComputedStyle(root).scrollPaddingTop) || 80) + view / 4;
      var atEnd = window.scrollY + view >= root.scrollHeight - 2;
      var current = null;
      for (var i = 0; i < headings.length; i++) {
        var top = headings[i].getBoundingClientRect().top;
        if (top <= line || (atEnd && top < view)) current = headings[i].id;
      }
      if (current === marked) return;
      if (marked) byId[marked].removeAttribute('aria-current');
      if (current) byId[current].setAttribute('aria-current', 'true');
      marked = current;
    }

    var pending = false;
    function schedule() {
      if (pending) return;
      pending = true;
      window.requestAnimationFrame(function () { pending = false; mark(); });
    }
    window.addEventListener('scroll', schedule, { passive: true });
    window.addEventListener('resize', schedule);
    mark();
  }
})();
