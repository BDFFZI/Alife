(() => {
    "use strict";
    const get = id => document.getElementById(id);
    const canvas = get("sprite"), hit = get("grab"), subtitle = get("subtitle");
    const ctx = canvas.getContext("2d", { alpha: true });
    const post = (type, data = {}) => window.alifeWindow?.postMessage({ type, ...data });
    const subtitleRhythm = [1, 2, 3, 2, 1, 2, 2, 1, 2, 3, 3, 2];
    let pack, current, currentAudio, lastVideoTime = 0, press = null;
    let effectsMuted = false;
    let voiceLevel = 0, subtitleText = "", subtitleStart = 0;

    function drawMouth({ image, x, y, amplitude = 1 }) {
        let level = voiceLevel;
        if (!pack.hasSpeech) {
            // Match the default subtitle pace, linking syllables until punctuation.
            const index = Math.floor((Date.now() - subtitleStart) / 150);
            if (!/[\p{L}\p{N}]/u.test(subtitleText[index] ?? "")) return;
            level = subtitleRhythm[index % subtitleRhythm.length];
        }
        const frame = Math.min(4, Math.max(0, Math.round(level * amplitude)));
        if (!frame) return;
        const width = image.naturalWidth / 4, height = image.naturalHeight;
        ctx.drawImage(image, (frame - 1) * width, 0, width, height, x, y, width, height);
    }

    function release(video, audio) {
        video.onended = video.onerror = null;
        video.pause();
        video.removeAttribute("src");
        video.load();
        video.remove();
        releaseAudio(audio);
    }

    function releaseAudio(audio) {
        if (!audio) return;
        audio.onended = audio.onerror = null;
        audio.pause();
        audio.removeAttribute("src");
        audio.load();
    }

    function prepare(video, url, width, height) {
        video.muted = true;
        video.playsInline = true;
        video.preload = "auto";
        document.body.append(video);
        return new Promise((resolve, reject) => {
            const timeout = setTimeout(() => finish(false), 5000);
            function finish(ok) {
                clearTimeout(timeout);
                video.onloadeddata = video.onerror = null;
                if (ok) resolve();
                else reject(new Error("无法解码桌宠视频"));
            }
            video.onerror = () => finish(false);
            video.onloadeddata = () => finish(
                (width == null || (video.videoWidth === width && video.videoHeight === height)) &&
                video.videoWidth >= 16 && video.videoHeight >= 16 &&
                video.videoWidth <= 1024 && video.videoHeight <= 1024 &&
                video.duration > 0 && video.duration <= 15);
            video.src = url;
        });
    }

    function fitCanvas(msg) {
        if (msg.spriteWidth && msg.spriteHeight) {
            document.body.style.setProperty("--sprite-height", msg.spriteHeight + "px");
            const stage = get("stage");
            stage.style.width = msg.spriteWidth + "px";
            if (msg.padding != null) stage.style.left = msg.padding + "px";
        }
    }

    function checkAlpha(video) {
        const probe = document.createElement("canvas");
        probe.width = probe.height = 40;
        const pixels = probe.getContext("2d");
        pixels.drawImage(video, 0, 0, 40, 40);
        const rgba = pixels.getImageData(0, 0, 40, 40).data;
        let transparent = 0, opaque = 0;
        for (let i = 3; i < rgba.length; i += 4) {
            if (rgba[i] < 8) transparent++;
            if (rgba[i] > 200) opaque++;
        }
        if (transparent < 4 || opaque < 4) throw new Error("首帧需要透明背景和可见角色");
    }

    function draw(video, msg, icon, fitted = false) {
        if (current !== video) return;
        if (video.loop && currentAudio && currentAudio.loop && video.currentTime < lastVideoTime - .2)
            currentAudio.currentTime = video.currentTime;
        lastVideoTime = video.currentTime;
        if (!video.seeking && video.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA) {
            if (fitted == false) {
                const width = msg.canvasWidth ?? pack.width, height = msg.canvasHeight ?? pack.height;
                if (canvas.width !== width || canvas.height !== height) {
                    canvas.width = width;
                    canvas.height = height;
                }
                fitted = true;
            }
            const { width: w, height: h } = canvas;
            ctx.setTransform(msg.mirrored ? -1 : 1, 0, 0, 1, msg.mirrored ? w : 0, 0);
            ctx.clearRect(0, 0, w, h);
            ctx.drawImage(video, 0, 0);
            if (msg.key === "idle" && pack.mouth && (voiceLevel || subtitleText)) drawMouth(pack.mouth);
            const box = icon && msg.iconTrack?.findLast(entry => entry[0] <= video.currentTime * 1000);
            if (box?.length === 5) {
                const [, x, y, width, height] = box;
                ctx.resetTransform();
                ctx.drawImage(icon, msg.mirrored ? w - x - width : x, y, width, height);
            }
        }
        if (video.ended) return;
        const next = () => draw(video, msg, icon, fitted);
        if (video.requestVideoFrameCallback) video.requestVideoFrameCallback(next);
        else requestAnimationFrame(next);
    }

    async function play(msg) {
        const { key, id } = msg;
        fitCanvas(msg);
        if (current) {
            release(current, currentAudio);
            currentAudio = null;
        }
        const video = current = document.createElement("video");
        video.loop = ["idle", "grabbed", "airborne", "shake", "move"].includes(key);
        const audio = !effectsMuted && pack.volume > 0 && msg.sound !== false ? currentAudio = new Audio() : null;
        let audioReady;
        if (audio) {
            audio.loop = video.loop;
            audio.volume = pack.volume;
            audio.preload = "auto";
            audioReady = new Promise(resolve => {
                let timeout;
                const finish = () => {
                    clearTimeout(timeout);
                    audio.oncanplay = audio.onerror = null;
                    resolve();
                };
                timeout = setTimeout(finish, 300);
                audio.oncanplay = audio.onerror = finish;
            });
            audio.src = msg.video;
        }
        const state = document.documentElement.dataset;
        if (key === "eat") hit.blur();
        try {
            await prepare(video, msg.video, msg.canvasWidth ?? pack.width, msg.canvasHeight ?? pack.height);
            if (audio) await audioReady;
            if (msg.performanceId) {
                const delay = msg.startAt - Date.now();
                if (delay > 0) await new Promise(resolve => setTimeout(resolve, delay));
                if (current !== video) return;
                const late = (Date.now() - msg.startAt) / 1000;
                if (late >= video.duration) throw new Error("合演已错过播放时间");
                if (late > .04) video.currentTime = late;
            }
            if (current !== video) return;
            if (id === 0) checkAlpha(video);
            let icon;
            if (msg.fileIcon) {
                icon = new Image();
                icon.src = "data:image/png;base64," + msg.fileIcon;
                await icon.decode();
                if (current !== video) return;
            }
            let audioActive = audio !== null && !audio.muted && audio.error == null &&
                audio.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA;
            if (audio && audioActive == false) {
                if (currentAudio === audio) currentAudio = null;
                releaseAudio(audio);
            }
            let ended = false;
            let endedTimeout;
            const finishEnded = () => {
                if (current !== video || ended) return;
                if (video.ended == false) return;
                if (audioActive && audio.ended == false && audio.error == null) {
                    endedTimeout ??= setTimeout(() => {
                        if (current !== video) return;
                        audioActive = false;
                        if (currentAudio === audio) currentAudio = null;
                        releaseAudio(audio);
                        finishEnded();
                    }, 300);
                    return;
                }
                clearTimeout(endedTimeout);
                ended = true;
                post("ended", msg.performanceId
                    ? { key, id, performanceId: msg.performanceId }
                    : { key, id });
            };
            if (audioActive) {
                audio.onended = finishEnded;
                audio.onerror = () => {
                    audioActive = false;
                    if (currentAudio === audio) currentAudio = null;
                    releaseAudio(audio);
                    finishEnded();
                };
                if (video.currentTime > 0) audio.currentTime = video.currentTime;
                audio.play().catch(() => {
                    audioActive = false;
                    if (currentAudio === audio) currentAudio = null;
                    releaseAudio(audio);
                    finishEnded();
                });
            }
            video.onended = finishEnded;
            video.onerror = () => {
                if (current === video && audioActive) {
                    audioActive = false;
                    if (currentAudio === audio) currentAudio = null;
                    releaseAudio(audio);
                }
                clearTimeout(endedTimeout);
                post("error", { key, id });
            };
            await video.play();
            if (current !== video) return;
            lastVideoTime = video.currentTime;
            draw(video, msg, icon);
            state.state = key;
        } catch {
            if (audio) {
                if (currentAudio === audio) currentAudio = null;
                releaseAudio(audio);
            }
            if (id === 0) throw new Error("待机视频载入失败");
            if (current === video) post("error", { key, id });
        }
    }

    async function checkPerformance(msg) {
        const video = document.createElement("video");
        try {
            await prepare(video, msg.video);
            post("compatible", { id: msg.id, duration: video.duration, width: video.videoWidth, height: video.videoHeight });
        } catch {
            post("compatible", { id: msg.id, duration: 0, width: 0, height: 0 });
        } finally {
            release(video);
        }
    }

    async function initialize(data) {
        pack = data;
        document.body.style.setProperty("--caption-height", data.captionHeight + "px");
        document.body.style.setProperty("--sprite-height", data.spriteHeight + "px");
        Object.assign(get("stage").style, { left: data.sidePadding + "px", width: data.spriteWidth + "px" });
        canvas.width = data.width;
        canvas.height = data.height;
        const [x, y, w, h] = data.hitbox.map(v => (v * 100) + "%");
        Object.assign(hit.style, { left: x, top: y, width: w, height: h });
        try {
            if (data.mouth) {
                const { url, x, y } = data.mouth;
                const image = new Image();
                image.src = url;
                await image.decode();
                if (image.naturalWidth % 4 || x < 0 || y < 0 ||
                    x + image.naturalWidth / 4 > canvas.width || y + image.naturalHeight > canvas.height)
                    throw new Error("嘴型图需要四格等宽，且单格不能超出画布");
                data.mouth.image = image;
            }
            await play({ key: "idle", video: data.idle, id: 0, canvasWidth: data.width, canvasHeight: data.height,
                spriteWidth: data.spriteWidth, spriteHeight: data.spriteHeight, padding: data.sidePadding });
            post("loaded");
        } catch { post("load-error"); }
    }

    // Capture the pointer on the HTML hit area; host motion is controlled by native coordinates and does not depend on clip frames.
    const point = event => ({ x: event.screenX, y: event.screenY });
    let strokeStart, direction, lastStroke = 0, nextStroke = 0;
    function leave() {
        strokeStart = direction = undefined;
    }
    hit.addEventListener("pointerleave", leave);
    hit.addEventListener("dblclick", event => {
        if (event.button === 0) post("poke", point(event));
    });
    hit.addEventListener("pointerdown", event => {
        leave();
        if (!pack || event.button !== 0 || press !== null) return;
        event.preventDefault();
        press = event.pointerId;
        hit.setPointerCapture(press);
        post("grab", point(event));
    });
    hit.addEventListener("pointermove", event => {
        if (event.pointerId === press) { post("pointer", point(event)); return; }
        if (!pack || event.buttons || event.pointerType !== "mouse") return;
        const now = performance.now();
        if (now - lastStroke > 450) leave();
        lastStroke = now;
        const cursor = point(event);
        strokeStart ??= cursor;
        const dx = cursor.x - strokeStart.x, dy = cursor.y - strokeStart.y;
        if (Math.hypot(dx, dy) < hit.clientWidth * .25) return;
        if (direction && direction.x * dx + direction.y * dy < 0 && now >= nextStroke) {
            post("stroke", cursor);
            nextStroke = now + 1400;
        }
        strokeStart = cursor;
        direction = { x: dx, y: dy };
    });
    function finish(event, type) {
        if (event.pointerId !== press) return;
        const id = press;
        press = null;
        post(type, point(event));
        if (hit.hasPointerCapture(id)) hit.releasePointerCapture(id);
    }
    hit.addEventListener("pointerup", event => finish(event, "release"));
    hit.addEventListener("pointercancel", event => finish(event, "cancel"));
    hit.addEventListener("lostpointercapture", event => finish(event, "cancel"));
    window.addEventListener("blur", () => {
        if (press === null) return;
        const id = press;
        press = null;
        post("cancel");
        if (hit.hasPointerCapture(id)) hit.releasePointerCapture(id);
    });

    // Handle file drops here so WebView2 cannot navigate away from the pet.
    window.addEventListener("dragover", event => {
        event.preventDefault();
        const data = event.dataTransfer;
        if (!data.types.includes("Files")) return;
        const accept = pack?.canRecycle && event.target === hit && data.items.length === 1;
        data.dropEffect = accept ? "copy" : "none";
        const hint = !pack?.canRecycle ? "请先启用文件投喂并配置吃文件动画"
            : data.items.length !== 1 ? "一次只能投喂一个文件"
            : accept ? "松开后确认移入回收站" : "请拖到我身上";
        showSubtitle(hint, true);
    });
    window.addEventListener("drop", event => {
        event.preventDefault();
        const files = event.dataTransfer.files;
        if (!pack?.canRecycle || event.target !== hit || files.length !== 1) return;
        window.chrome.webview.postMessageWithAdditionalObjects("recycle", [files[0]]);
    });

    const captions = get("captions"), lines = subtitle.firstElementChild;
    const thought = get("thought"), working = get("using");
    let scrollTimer, hideTimer, speaking = false;

    function hideSpeech() {
        clearTimeout(scrollTimer);
        clearTimeout(hideTimer);
        subtitleText = "";
        speaking = false;
        subtitle.classList.remove("visible");
    }

    function scrollSpeech() {
        const step = parseFloat(getComputedStyle(lines).lineHeight);
        if (lines.scrollHeight - lines.scrollTop - lines.clientHeight <= 1) return;
        lines.scrollBy({ top: step, behavior: "smooth" });
        scrollTimer = setTimeout(scrollSpeech, 1050);
    }

    function showSubtitle(text, reaction = false) {
        if (text == null) {
            hideSpeech();
            return;
        }
        if (!reaction && pack.mouth && !pack.hasSpeech) {
            subtitleStart = Date.now();
            subtitleText = text;
        }
        if (!text) {
            // A closing Speak can be followed immediately by another Speak.
            if (speaking) {
                clearTimeout(hideTimer);
                hideTimer = setTimeout(hideSpeech, 250);
            }
            return;
        }
        if (reaction && (!working.hidden || speaking || thought.classList.contains("visible"))) return;
        if (reaction && subtitle.classList.contains("visible") && lines.textContent === text) return;

        clearTimeout(hideTimer);
        clearTimeout(scrollTimer);
        thought.classList.remove("visible");
        const continuing = speaking && !reaction;
        speaking = !reaction;
        if (!continuing) lines.replaceChildren();
        while (lines.firstChild && lines.firstChild.offsetHeight <= lines.scrollTop) {
            const offset = lines.scrollTop - lines.firstChild.offsetHeight;
            lines.firstChild.remove();
            lines.scrollTop = offset;
        }
        const row = document.createElement("div");
        row.textContent = text;
        const oldHeight = lines.clientHeight;
        lines.append(row);
        subtitle.classList.add("visible");
        if (continuing) {
            row.animate([{ opacity: 0, transform: "translateY(8px)" }, { opacity: 1, transform: "none" }], 300);
            const height = lines.clientHeight;
            if (height > oldHeight) {
                lines.animate([{ height: oldHeight + "px" }, { height: height + "px" }], 300);
                scrollTimer = setTimeout(scrollSpeech, 1050);
            } else scrollSpeech();
        } else {
            scrollTimer = setTimeout(scrollSpeech, 1200);
        }
        if (reaction) hideTimer = setTimeout(hideSpeech, Math.max(1500, text.length * 150));
    }

    function showThought(text, seconds) {
        const preview = text.replace(/\s+/g, " ").trim();
        if (!preview) {
            thought.classList.remove("visible");
            return;
        }
        hideSpeech();
        const line = thought.firstElementChild;
        if (line.textContent !== preview) {
            if (thought.classList.contains("visible")) {
                const previous = line.cloneNode(true);
                line.after(previous);
                previous.animate({ opacity: [1, 0] }, 200).onfinish = () => previous.remove();
                line.animate({ opacity: [0, 1] }, 200);
            }
            line.textContent = preview;
        }
        thought.lastElementChild.textContent = seconds + "s";
        thought.classList.add("visible");
    }

    window.alifeWindow?.onMessage(msg => {
        if (typeof msg === "string") {
            try { msg = JSON.parse(msg); } catch { return; }
        }
        if (!msg || typeof msg.type !== "string") return;
        if (msg.type === "pack") void initialize(msg);
        else if (msg.type === "muteEffects") {
            effectsMuted = msg.muted;
            if (effectsMuted && currentAudio) currentAudio.muted = true;
        }
        else if (msg.type === "check") void checkPerformance(msg);
        else if (msg.type === "mouth") voiceLevel = msg.level;
        else if (msg.type === "play") void play(msg);
        else if (msg.type === "using") {
            working.hidden = !msg.active;
            if (!msg.active && speaking) showSubtitle("");
        }
        else if (msg.type === "thought") showThought(msg.text, msg.seconds);
        else if (msg.type === "placement") {
            captions.classList.toggle("below", msg.below);
            captions.style.setProperty("--clip-left", msg.left + "px");
            captions.style.setProperty("--clip-right", msg.right + "px");
        }
        else if (msg.type === "subtitle") showSubtitle(msg.text);
        else if (msg.type === "reaction") showSubtitle(msg.text, true);
    });
    post("ready");
})();
