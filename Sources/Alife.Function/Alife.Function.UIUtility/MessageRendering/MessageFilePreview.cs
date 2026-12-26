namespace Alife.Function.MessageRendering;

public static class MessageFilePreview
{
    public static readonly string Script = """
        window.alifePreviewFile = ({ name, file, size, kind, local }, imageSource) => {
            const source = file || imageSource;
            const mime = source.slice(5, source.indexOf(';'));
            const dialog = document.createElement('dialog');
            dialog.className = 'message-content-preview';
            dialog.setAttribute('aria-label', name);
            dialog.style.cssText = 'position:fixed;inset:0;width:100%;height:100%;max-width:none;max-height:none;margin:0;padding:0;border:0;background:rgba(0,0,0,.9);color:white;overflow:hidden';
            dialog.innerHTML = `
                <style>
                    .message-content-preview .preview-bar {position:absolute;inset:8px 8px auto;display:flex;align-items:center;justify-content:flex-end;gap:4px;flex-wrap:wrap}
                    .message-content-preview button {min-width:40px;height:42px;padding:0 10px;border:0;border-radius:22px;background:rgba(45,45,45,.93);color:white;font:600 14px system-ui;cursor:pointer;touch-action:manipulation}
                    .message-content-preview button:hover {background:var(--alife-primary)}
                    .message-content-preview .message-content-viewport {position:absolute;inset:62px 12px 12px;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:14px;overflow:hidden;text-align:center;overflow-wrap:anywhere}
                    .message-content-preview .message-content-viewport img {width:100%;height:100%;object-fit:contain;pointer-events:none}
                    .message-content-preview pre {width:min(900px,100%);min-height:0;overflow:auto;white-space:pre-wrap;overflow-wrap:anywhere;text-align:left;padding:16px;margin:0;box-sizing:border-box;border-radius:10px;color:var(--alife-text);background:var(--alife-bg-container);font:14px/1.65 monospace;user-select:text}
                </style>
                <div class="message-content-viewport"></div>
                <div class="preview-bar">
                    <button type="button" class="message-content-save">保存</button>
                    <button type="button" aria-label="关闭预览">×</button>
                </div>`;
            const view = dialog.querySelector('.message-content-viewport');
            const bar = dialog.querySelector('.preview-bar');
            const close = bar.lastElementChild;
            close.onclick = () => dialog.close();
            bar.firstElementChild.onclick = () => {
                const link = document.createElement('a');
                link.download = name;
                link.href = source.replace(';base64,', ';name=' + encodeURIComponent(name) + ';base64,');
                document.body.append(link);
                link.click();
                link.remove();
            };
            if (local) {
                const reveal = document.createElement('button');
                reveal.textContent = '定位';
                reveal.onclick = () => dialog.close('reveal');
                bar.prepend(reveal);
            }
            let moved = false;
            dialog.onclick = event => {
                if (!moved && (event.target === dialog || event.target === view)) dialog.close();
                moved = false;
            };
            if (kind === 'image') {
                view.style.cssText = 'inset:0;touch-action:none;user-select:none';
                const image = document.createElement('img');
                image.draggable = false;
                image.alt = name;
                image.src = source;
                view.append(image);
                bar.insertAdjacentHTML('afterbegin', `
                    <span class="message-content-zoom">100%</span>
                    <button type="button" aria-label="缩小">－</button>
                    <button type="button" title="适应窗口">适应</button>
                    <button type="button" aria-label="放大">＋</button>`);
                let zoom = 1, x = 0, y = 0;
                function update(factor) {
                    zoom = Math.min(8, Math.max(1, zoom * factor));
                    if (zoom === 1) x = y = 0;
                    image.style.transform = `translate(${x}px,${y}px) scale(${zoom})`;
                    view.style.cursor = zoom > 1 ? 'grab' : 'default';
                    bar.firstElementChild.textContent = Math.round(zoom * 100) + '%';
                }
                bar.children[1].onclick = () => update(0.8);
                bar.children[2].onclick = () => update(0);
                bar.children[3].onclick = () => update(1.25);
                view.onwheel = event => {
                    event.preventDefault();
                    update(event.deltaY < 0 ? 1.25 : 0.8);
                };
                let originX, originY;
                view.onpointerdown = event => {
                    moved = false;
                    if (zoom === 1 || !event.isPrimary || event.button !== 0) return;
                    event.preventDefault();
                    originX = event.clientX - x;
                    originY = event.clientY - y;
                    view.setPointerCapture(event.pointerId);
                };
                view.onpointermove = event => {
                    if (zoom === 1 || !event.isPrimary || !view.hasPointerCapture(event.pointerId)) return;
                    x = event.clientX - originX;
                    y = event.clientY - originY;
                    moved = true;
                    update(1);
                };
            } else {
                const info = document.createElement('div');
                info.textContent = name + ' · ' + mime + ' · ' + size + ' 字节';
                view.append(info);
                if (kind === 'audio' || kind === 'video') {
                    const player = document.createElement(kind);
                    player.controls = true;
                    player.playsInline = true;
                    player.style.cssText = 'width:min(100%,900px);min-height:0;max-height:85%;object-fit:contain';
                    player.src = source;
                    view.append(player);
                } else if (/^(text\/|application\/(json|xml|javascript)$)/i.test(mime)) {
                    const raw = atob(source.slice(source.indexOf(',') + 1));
                    const bytes = new Uint8Array(raw.length);
                    for (let index = 0; index < raw.length; index++) bytes[index] = raw.charCodeAt(index);
                    const text = document.createElement('pre');
                    text.textContent = new TextDecoder().decode(bytes);
                    view.append(text);
                }
            }
            document.body.append(dialog);
            dialog.showModal();
            return new Promise(resolve => {
                dialog.onclose = () => {
                    dialog.querySelector('audio,video')?.pause();
                    dialog.remove();
                    resolve(dialog.returnValue === 'reveal');
                };
            });
        };
        """;
}
