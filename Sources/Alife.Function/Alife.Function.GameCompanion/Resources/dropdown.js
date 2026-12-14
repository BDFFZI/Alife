// 触摸可用的下拉菜单：原生 select 仍是状态源，只把外观换成按钮 + 列表。
// Android 宿主窗口不是 Activity，WebView 的原生 select 弹层不会显示。
(function () {
  // Android WebView 可能报告 pointer:fine（宿主会注入鼠标 hover），按 UA 判定更可靠。
  if (/Android/i.test(navigator.userAgent))
    document.documentElement.classList.add('touch-ui');

  window.CompanionDropdown = function (select, button, list) {
    const label = button.querySelector('.dd-label');

    function render() {
      list.innerHTML = '';
      for (const option of select.options) {
        const item = document.createElement('div');
        item.className = 'dd-item' + (option.value === select.value ? ' selected' : '');
        item.textContent = option.textContent;
        item.addEventListener('click', (e) => {
          e.stopPropagation();
          close();
          if (select.value === option.value) return;
          select.value = option.value;
          select.dispatchEvent(new Event('change'));
        });
        list.appendChild(item);
      }
      label.textContent = select.selectedOptions[0]?.textContent || '（暂无）';
      setEnabled();
    }

    function setEnabled() {
      button.disabled = select.disabled;
      if (select.disabled) close();
    }

    function open() {
      if (select.disabled || select.options.length === 0) return;
      render();
      list.classList.add('open');
    }

    function close() {
      list.classList.remove('open');
    }

    button.addEventListener('click', (e) => {
      e.stopPropagation();
      if (list.classList.contains('open')) close();
      else open();
    });
    document.addEventListener('pointerdown', (e) => {
      if (button.contains(e.target) || list.contains(e.target)) return;
      close();
    }, true);
    select.addEventListener('change', render);
    new MutationObserver(render).observe(select, { childList: true, subtree: true });
    render();

    return { render, setEnabled, close };
  };

  // 给动态生成的 select 自动套一层：原生 select 保留宽度与状态，触摸端只把外观换成按钮。
  window.CompanionDropdown.Auto = function (root, themeClass) {
    function enhance(select) {
      if (select.dataset.ddAuto) return;
      select.dataset.ddAuto = '1';

      const wrapper = document.createElement('div');
      wrapper.className = 'dd dd-auto' + (themeClass ? ' ' + themeClass : '');
      select.parentNode.insertBefore(wrapper, select);
      wrapper.appendChild(select);

      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'dd-btn';
      button.innerHTML = '<span class="dd-label"></span><span class="dd-arrow">▾</span>';
      const list = document.createElement('div');
      list.className = 'dd-list';
      wrapper.append(button, list);

      window.CompanionDropdown(select, button, list);
    }

    function scan() {
      root.querySelectorAll('select:not([data-dd-auto])').forEach(enhance);
    }

    new MutationObserver(scan).observe(root, { childList: true, subtree: true });
    scan();
  };
})();
