// 对话看板的通用浏览器行为：贴底跟随、输入框按键。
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
        cancelAnimationFrame(stream.frame);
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
            const previousTop = stream.lastScrollTop;
            if (Math.abs(top - previousTop) < 1) return;
            stream.lastScrollTop = top;
            if (stream.programmaticTop !== null && Math.abs(top - stream.programmaticTop) < 1) {
                stream.programmaticTop = null;
                return;
            }
            stream.programmaticTop = null;
            if (top < previousTop) {
                // 懒排版收缩导致的最大滚动位置夹紧也会让 scrollTop 变小，仍在底部时不算用户离开。
                if (area.scrollHeight - area.scrollTop - area.clientHeight >= 1)
                    setPinned(stream, false);
                return;
            }
            setPinned(stream, isNearBottom(area));
        }, { passive: true, signal: controller.signal });
        stream.observer.observe(area, { childList: true, subtree: true, characterData: true });
        stream.resizeObserver?.observe(content);
        stream.resizeObserver?.observe(area);
        streams.set(streamId, stream);
        setPinned(stream, true);
        scrollToBottom(stream);
    }

    export function releaseStream(streamId) {
        const stream = streams.get(streamId);
        if (!stream || stream.area.isConnected) return;
        release(stream);
        streams.delete(streamId);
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
            dotNetRef.invokeMethodAsync("OnEnterAsync", text);
        });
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
