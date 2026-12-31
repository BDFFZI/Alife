export function observe(root, receiver) {
    let columns, rows;
    function measure() {
        const grid = root.querySelector('.wr-items');
        if (!grid?.clientWidth || !grid.firstElementChild) return;
        const body = grid.parentElement;
        const style = getComputedStyle(grid);
        const gap = parseFloat(style.rowGap);
        const height = parseFloat(getComputedStyle(grid.firstElementChild).minHeight);
        const available = body.clientHeight - grid.offsetTop - parseFloat(getComputedStyle(body).paddingBottom);
        const across = style.gridTemplateColumns.split(' ').length;
        const down = Math.floor((available + gap) / (height + gap));
        if (columns === across && rows === down) return;
        columns = across;
        rows = down;
        return receiver.invokeMethodAsync('SetGridSize', columns, rows);
    }
    const observer = new ResizeObserver(measure);
    observer.observe(root);
    return { measure, disconnect: () => observer.disconnect() };
}
