export function observe(shell) {
    const revealTab = () => shell.querySelector('.alife-shell-body > .ant-tabs > .ant-tabs-nav .ant-tabs-tab-active')
        ?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    const revealPlugin = () => shell.querySelector('.plugin-directory .ant-menu-item-selected')
        ?.scrollIntoView({ block: 'nearest' });

    const resize = new ResizeObserver(() => {
        revealTab();
        revealPlugin();
    });
    resize.observe(shell);
    const selection = new MutationObserver(changes => {
        for (const { target } of changes) {
            if (target.matches('.ant-tabs-tab-btn[aria-selected="true"]')) revealTab();
            if (target.matches('.plugin-picker[aria-expanded="true"]')) revealPlugin();
        }
    });
    selection.observe(shell, {
        subtree: true, attributeFilter: ['aria-selected', 'aria-expanded']
    });
    return {
        disconnect() {
            resize.disconnect();
            selection.disconnect();
        }
    };
}
