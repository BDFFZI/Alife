// Center positions and visible footprints in viewport CSS pixels.
window.snapDesktop = function (x, y, width, height, targets, screenWidth=innerWidth, screenHeight=innerHeight) {
    const threshold = 10;
    let best = Infinity, result = {x, y};
    for (const target of targets) {
        const dx = x - target.x, dy = y - target.y;
        const spanX = (width + target.width) / 2, spanY = (height + target.height) / 2;
        if (Math.abs(dx) > spanX + threshold || Math.abs(dy) > spanY + threshold) continue;
        // 物品底部中心已放进台面时保留手动位置，不拉回外框或邻近摆件。
        const inset = dy + spanY;
        if (target.surface && Math.abs(dx) < target.width / 2 && inset > 0 && inset < target.height) return {x,y};
        const side = Math.abs(Math.abs(dx) - spanX) <= threshold;
        const end = Math.abs(Math.abs(dy) - spanY) <= threshold;
        if (!side && !end) continue;
        const left = side ? target.x + Math.sign(dx) * spanX : aligned(x, target.x, width, target.width);
        const top = end ? target.y + Math.sign(dy) * spanY : aligned(y, target.y, height, target.height);
        if (left < width / 2 || left > screenWidth - width / 2 ||
            top < height / 2 || top > screenHeight - height / 2) continue;
        const distance = Math.hypot(x - left, y - top);
        if (distance < best) {
            result = {x:left, y:top};
            best = distance;
        }
    }
    return result;

    function aligned(value, center, size, otherSize) {
        const offset = (size - otherSize) / 2;
        let match = value, distance = threshold;
        for (const point of [center, center - offset, center + offset]) {
            const delta = Math.abs(value - point);
            if (delta <= distance) { match = point; distance = delta; }
        }
        return match;
    }
};
