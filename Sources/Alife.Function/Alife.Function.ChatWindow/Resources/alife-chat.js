// 对话看板专用的浏览器侧行为：贴底跟随、输入框按键与粘贴、消息区高度拖拽。
// 脚本随插件注入，不依赖客户端 wwwroot；重复注入时复用已有的消息流登记表。

(() => {
    const bottomThreshold = 48;
    const existing = window.__alifeChat;
    const streams = existing?.streams ?? new Map();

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

    function setupStream(bodyId, streamId) {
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

    function scrollToLatest(streamId) {
        const stream = streams.get(streamId);
        if (!stream) return;

        setPinned(stream, true);
        scrollToBottom(stream);
    }

    function setupEnter(elementId, dotNetRef) {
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

    function setupPaste(elementId, dotNetRef) {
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

    function insertAtCursor(elementId, text) {
        const area = document.getElementById(elementId);
        if (area) editValue(area, text, false);
    }

    function appendLine(elementId, text) {
        const area = document.getElementById(elementId);
        if (area) editValue(area, text, true);
    }

    function appendText(elementId, text) {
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

    function clearInput(elementId) {
        const area = document.getElementById(elementId);
        if (!area) return;

        clearValue(area);
    }

    function readInput(elementId) {
        const area = document.getElementById(elementId);
        return area ? area.value : "";
    }

    function setupVoice(button, dotNetRef) {
        if (!button || button.dataset.chatVoiceBound === "true") return;

        button.dataset.chatVoiceBound = "true";
        const holdThreshold = 350;
        let pointerId = null;
        let pressedAt = 0;
        let wasRecording = false;
        let recording = false;
        let version = 0;

        function start() {
            const current = ++version;
            recording = true;
            dotNetRef.invokeMethodAsync("StartVoiceAsync").then(started => {
                if (current === version && started === false)
                    recording = false;
            });
        }

        function stop() {
            if (recording === false) return;

            recording = false;
            version++;
            dotNetRef.invokeMethodAsync("StopVoiceAsync");
        }

        button.addEventListener("pointerdown", event => {
            if (pointerId !== null) return;
            if (event.pointerType === "mouse" && event.button !== 0) return;

            event.preventDefault();
            pointerId = event.pointerId;
            pressedAt = performance.now();
            wasRecording = recording;
            button.setPointerCapture(event.pointerId);
            if (wasRecording === false) start();
        });

        function finish(event, cancelled) {
            if (pointerId === null || event.pointerId !== pointerId) return;

            const pressedFor = performance.now() - pressedAt;
            const was = wasRecording;
            pointerId = null;
            wasRecording = false;
            if (recording === false) return;
            // 点按开始后松手继续保持识别；再次点按（按下时已在录音）或按住超过阈值，松手结束。
            if (cancelled === false && was === false && pressedFor < holdThreshold)
                return;

            stop();
        }

        button.addEventListener("pointerup", event => finish(event, false));
        button.addEventListener("pointercancel", event => finish(event, true));
        button.addEventListener("lostpointercapture", event => finish(event, true));
        button.addEventListener("contextmenu", event => event.preventDefault());
    }

    function setupSplitter(splitterId, streamId, minStream, minInput) {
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

    window.__alifeChat = {
        streams,
        setupStream,
        scrollToLatest,
        setupEnter,
        setupPaste,
        insertAtCursor,
        appendLine,
        appendText,
        clearInput,
        readInput,
        setupVoice,
        setupSplitter,
    };
})();
