// 两个窗口共用同一拖放和粘贴入口。离开 drop 回调后浏览器会撤销对 DataTransfer 的访问。
function bindChatFiles(panel, maxBytes, receiver) {
    const controller = new AbortController();
    const options = { signal: controller.signal };
    const report = text => receiver.invokeMethodAsync('ReportError', text);
    let depth = 0;
    let queue = Promise.resolve();

    async function add(file, name) {
        if (file.size > maxBytes)
            return report(`文件「${name}」超过 ${maxBytes / 1024 / 1024} MB 限制`);
        const data = await new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(reader.result.slice(reader.result.indexOf(',') + 1));
            reader.onerror = () => reject(reader.error);
            reader.readAsDataURL(file);
        });
        if (!controller.signal.aborted)
            await receiver.invokeMethodAsync('AddFile', name, data);
    }

    async function visit(entry, file, prefix = '') {
        if (controller.signal.aborted) return;
        const name = prefix + (entry?.name ?? file.name);
        try {
            if (entry?.isDirectory) {
                const reader = entry.createReader();
                let count = 0;
                while (!controller.signal.aborted) {
                    const batch = await new Promise((resolve, reject) => reader.readEntries(resolve, reject));
                    if (!batch.length) break;
                    count += batch.length;
                    for (const child of batch)
                        await visit(child, null, name + '/');
                }
                // null 表示空目录，空字符串是零字节文件的 Base64。
                if (!count && !controller.signal.aborted)
                    await receiver.invokeMethodAsync('AddFile', name, null);
            } else {
                await add(file ?? await new Promise((resolve, reject) => entry.file(resolve, reject)), name);
            }
        } catch (error) {
            if (!controller.signal.aborted)
                await report(`无法添加「${name}」：${error.message}`);
        }
    }

    function receive(event) {
        const transfer = event.dataTransfer ?? event.clipboardData;
        if (!transfer?.types.includes('Files')) return;
        event.preventDefault();
        clear();
        const items = Array.from(transfer.items).filter(item => item.kind === 'file')
            .map(item => [item.webkitGetAsEntry?.(), item.getAsFile()]);
        if (!items.length)
            for (const file of transfer.files) items.push([null, file]);
        for (const [entry, file] of items) {
            if (entry || file) queue = queue.then(() => visit(entry, file));
        }
    }

    function clear() {
        depth = 0;
        panel.classList.remove('chat-files-target');
    }
    panel.addEventListener('dragenter', event => {
        if (!event.dataTransfer.types.includes('Files')) return;
        event.preventDefault();
        depth++;
        panel.classList.add('chat-files-target');
    }, options);
    panel.addEventListener('dragover', event => {
        if (!event.dataTransfer.types.includes('Files')) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = 'copy';
    }, options);
    panel.addEventListener('dragleave', () => {
        if (depth && --depth === 0) clear();
    }, options);
    panel.addEventListener('drop', receive, options);
    panel.addEventListener('paste', receive, options);
    controller.signal.addEventListener('abort', clear);
    return controller;
}
