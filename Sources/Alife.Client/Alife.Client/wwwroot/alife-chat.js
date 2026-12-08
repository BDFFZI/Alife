// 对话看板的通用浏览器行为：贴底跟随、输入框按键与粘贴、消息区高度拖拽。
// 作为模块由对话看板按固定 URL 导入，模块状态在组件重建后仍然保留。

const bottomThreshold = 48;
const streams = new Map();

    function isNearBottom(area) {
        return area.scrollHeight - area.scrollTop - area.clientHeight < bottomThreshold;
    }

    function scrollToBottom(stream) {
        const area = stream.area;
        const target = area.scrollHeight - area.clientHeight;
        // 位置没有变化时不会触发 scroll 事件，不能留下记录，否则下一次真正的用户滚动会被误吞。
        if (Math.abs(area.scrollTop - target) < 1) return;
        area.scrollTop = target;
        // 写入可能被当时的最大滚动位置截断，记录实际落点，这条 scroll 事件才不会被当成用户滚动。
        stream.programmaticTop = area.scrollTop;
        stream.lastScrollTop = area.scrollTop;
    }

    function setPinned(stream, value) {
        stream.pinned = value;
        stream.body.dataset.atBottom = value ? "true" : "false";
        // 贴底时由 rAF 直接写 scrollTop，关掉浏览器锚定避免两者互相拉扯；
        // 用户回看历史时交给浏览器锚定，离屏消息懒排版后视口才不会跳。
        const anchor = value ? "none" : "auto";
        if (stream.anchor !== anchor) {
            stream.area.style.overflowAnchor = anchor;
            stream.anchor = anchor;
        }
    }

    // 流式输出每来一个字都会改动 DOM，逐次设 scrollTop 会让滚动条来回跳；
    // 一帧内只做一次贴底，且只在用户本来就停在底部时才动。
    function stickToBottom(stream) {
        if (stream.pinned == false || stream.frame) return;
        stream.frame = requestAnimationFrame(() => {
            stream.frame = 0;
            if (stream.pinned == false) return;
            scrollToBottom(stream);
        });
    }

    function release(stream) {
        stream.controller.abort();
        stream.observer.disconnect();
        stream.resizeObserver?.disconnect();
    }

    export function setupStream(bodyId, streamId) {
        const body = document.getElementById(bodyId);
        const area = document.getElementById(streamId);
        if (!body || !area) return;

        const current = streams.get(streamId);
        if (current && current.area === area) return;
        if (current) release(current);

        const controller = new AbortController();
        const content = area.querySelector(":scope > .chat-stream-content");
        const stream = {
            body: body,
            area: area,
            controller: controller,
            pinned: true,
            frame: 0,
            programmaticTop: null,
            lastScrollTop: area.scrollTop,
            observer: new MutationObserver(() => stickToBottom(stream)),
            resizeObserver: content ? new ResizeObserver(() => {
                if (stream.pinned) scrollToBottom(stream);
            }) : null,
        };
        area.addEventListener("scroll", () => {
            const top = area.scrollTop;
            if (Math.abs(top - stream.lastScrollTop) < 1) return;
            stream.lastScrollTop = top;
            if (stream.programmaticTop !== null && Math.abs(top - stream.programmaticTop) < 1) {
                stream.programmaticTop = null;
                return;
            }
            stream.programmaticTop = null;
            setPinned(stream, isNearBottom(area));
        }, { passive: true, signal: controller.signal });
        stream.observer.observe(area, { childList: true, subtree: true, characterData: true });
        stream.resizeObserver?.observe(content);
        streams.set(streamId, stream);
        setPinned(stream, true);
        scrollToBottom(stream);
    }

    export function scrollToLatest(streamId) {
        const stream = streams.get(streamId);
        if (!stream) return;

        setPinned(stream, true);
        scrollToBottom(stream);
    }

    export function setupEnter(elementId, dotNetRef) {
        const area = document.getElementById(elementId);
        if (!area || area.dataset.chatEnterBound === "true") return;

        area.dataset.chatEnterBound = "true";
        let compositionEndedAt = 0;
        area.addEventListener("compositionstart", () => compositionEndedAt = 0);
        area.addEventListener("compositionend", () => compositionEndedAt = performance.now());
        area.addEventListener("keydown", (event) => {
            if (event.key !== "Enter" || event.shiftKey) return;
            if (event.isComposing || event.keyCode === 229) return;
            if (compositionEndedAt && performance.now() - compositionEndedAt < 50) return;

            event.preventDefault();
            event.stopPropagation();
            const text = area.value;
            clearValue(area);
            dotNetRef.invokeMethodAsync("OnEnterAsync", text);
        });
    }

    export function setupPaste(elementId, dotNetRef) {
        const area = document.getElementById(elementId);
        if (!area || area.dataset.chatPasteBound === "true") return;

        area.dataset.chatPasteBound = "true";
        const readAsBase64 = (file) => new Promise((resolve, reject) => {
            const reader = new FileReader();
            reader.onload = () => resolve(reader.result.split(",")[1]);
            reader.onerror = reject;
            reader.readAsDataURL(file);
        });

        const insertImagePaths = async (items) => {
            const paths = [];
            for (const item of items) {
                const file = item.getAsFile();
                if (!file) continue;

                const base64 = await readAsBase64(file);
                const extension = (item.type.split("/")[1] || "png").replace(/[^\w]/g, "");
                const path = await dotNetRef.invokeMethodAsync("CreateTempImageAsync", base64, extension);
                if (path) paths.push(path);
            }
            if (paths.length > 0) insertAtCursor(area.id, paths.join("\n"));
        };

        area.addEventListener("paste", (event) => {
            event.preventDefault();
            const clipboardData = event.clipboardData;
            if (!clipboardData) return;

            const files = Array.from(clipboardData.files ?? []).map(f => f.path).filter(p => p);
            if (files.length > 0) {
                insertAtCursor(area.id, files.join("\n"));
                return;
            }

            const images = Array.from(clipboardData.items ?? []).filter(i => i.kind === "file" && i.type.startsWith("image/"));
            if (images.length > 0) {
                insertImagePaths(images);
                return;
            }

            const text = clipboardData.getData("text") ?? "";
            if (text) insertAtCursor(area.id, text);
        });
    }

    function editValue(area, text, atEnd) {
        const position = area.value.length;
        const start = atEnd ? position : area.selectionStart;
        const end = atEnd ? position : area.selectionEnd;
        const value = atEnd && position > 0 && !area.value.endsWith("\n") ? "\n" + text : text;
        area.setRangeText(value, start, end, "end");
        area.dispatchEvent(new Event("input", { bubbles: true }));
    }

    export function insertAtCursor(elementId, text) {
        const area = document.getElementById(elementId);
        if (area) editValue(area, text, false);
    }

    export function appendLine(elementId, text) {
        const area = document.getElementById(elementId);
        if (area) editValue(area, text, true);
    }

    export function appendText(elementId, text) {
        const area = document.getElementById(elementId);
        if (!area) return;

        area.setRangeText(text, area.value.length, area.value.length, "end");
        area.dispatchEvent(new Event("input", { bubbles: true }));
        area.scrollTop = area.scrollHeight;
    }

    function clearValue(area) {
        area.value = "";
        area.dispatchEvent(new Event("input", { bubbles: true }));
    }

    export function clearInput(elementId) {
        const area = document.getElementById(elementId);
        if (!area) return;

        clearValue(area);
    }

    export function readInput(elementId) {
        const area = document.getElementById(elementId);
        return area ? area.value : "";
    }

    export function setupSplitter(splitterId, streamId, minStream, minInput) {
        const splitter = document.getElementById(splitterId);
        if (!splitter || splitter.dataset.chatSplitterBound === "true") return;

        const stream = document.getElementById(streamId);
        const container = splitter.parentElement;
        if (!stream || !container) return;

        splitter.dataset.chatSplitterBound = "true";
        splitter.addEventListener("mousedown", (downEvent) => {
            const startY = downEvent.clientY;
            const startHeight = stream.offsetHeight;
            const maxStreamHeight = container.clientHeight - splitter.offsetHeight - minInput;

            const move = (moveEvent) => {
                stream.style.flex = "none";
                stream.style.height = Math.min(maxStreamHeight, Math.max(minStream, startHeight + moveEvent.clientY - startY)) + "px";
            };
            const up = () => {
                document.body.style.cursor = "";
                document.body.style.userSelect = "";
                document.removeEventListener("mousemove", move);
                document.removeEventListener("mouseup", up);
            };

            document.body.style.cursor = "row-resize";
            document.body.style.userSelect = "none";
            document.addEventListener("mousemove", move);
            document.addEventListener("mouseup", up);
        });
    }
