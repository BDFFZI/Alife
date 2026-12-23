export function setupSplitter(splitterId, streamId, minStream, minInput) {
    const splitter = document.getElementById(splitterId);
    if (!splitter || splitter.dataset.chatSplitterBound === "true") return;

    const area = document.getElementById(streamId);
    const input = splitter.nextElementSibling;
    if (!area || !input) return;

    splitter.dataset.chatSplitterBound = "true";
    splitter.addEventListener("pointerdown", (downEvent) => {
        if (downEvent.button !== 0) return;
        downEvent.preventDefault();
        splitter.setPointerCapture(downEvent.pointerId);
        const startHeight = input.offsetHeight;
        const maxHeight = startHeight + area.clientHeight - minStream;
        const move = (event) => {
            input.style.height = Math.min(maxHeight, Math.max(minInput, startHeight + downEvent.clientY - event.clientY)) + "px";
        };
        const up = () => {
            document.body.style.cursor = "";
            document.body.style.userSelect = "";
            splitter.removeEventListener("pointermove", move);
        };

        document.body.style.cursor = "row-resize";
        document.body.style.userSelect = "none";
        splitter.addEventListener("pointermove", move);
        splitter.addEventListener("lostpointercapture", up, { once: true });
    });
}
