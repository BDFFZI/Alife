export function mount(frame, shop, html, css, landscape, portrait, items) {
    const window = frame.contentWindow,
        document = frame.contentDocument;
    const image = (bytes) =>
        'url(' + window.URL.createObjectURL(new window.Blob([bytes], { type: 'image/png' })) + ')';
    const style = document.createElement('style');
    style.textContent = css;
    document.head.append(style);
    document.documentElement.style.setProperty('--landscape', image(landscape));
    document.documentElement.style.setProperty('--portrait', image(portrait));
    document.documentElement.style.setProperty('--items', image(items));
    document.body.innerHTML = html;
    const $ = (id) => document.getElementById(id);
    const ask = $('ask'),
        slot = $('slot'),
        drawer = $('drawer'),
        cardRack = $('cards'),
        lines = $('lines');
    const initialPlaceholder = ask.placeholder;
    const reduced = window.matchMedia('(prefers-reduced-motion: reduce)');
    const first = (items) => Object.keys(items)[0];
    const countText = (items) =>
        Object.entries(items)
            .map(([name, n]) => name + ' ×' + n)
            .join('、');
    let current = null,
        busy = false,
        drag = null,
        context,
        icons = {};
    function node(tag, cls, text) {
        const e = document.createElement(tag);
        if (cls) e.className = cls;
        if (text !== undefined) e.textContent = text;
        return e;
    }
    function icon(name) {
        const src = name && icons[name];
        const e = node('i', 'icon');
        e.setAttribute('aria-hidden', 'true');
        if (src?.startsWith('data:image/')) {
            const img = node('img');
            img.src = src;
            e.append(img);
        } else if (!src || src === '📦' || src === '🪙') {
            e.classList.add('sheet', src === '🪙' ? 'coin' : 'gift');
        } else {
            e.classList.add('symbol');
            e.textContent = src;
        }
        return e;
    }
    function token(k, n) {
        const el = node('span', 'tok');
        el.append(icon(k), k + ' ×' + n);
        return el;
    }
    function note(text, cls = '') {
        lines.append(node('p', cls, text));
    }
    function term(label, items) {
        const row = node('div', 'term'),
            inner = node('div');
        row.append(node('span', '', label), inner);
        for (const [k, n] of Object.entries(items)) inner.append(token(k, n));
        if (!inner.childElementCount) inner.append('免费赠送');
        $('terms').append(row);
    }
    function beep(...freqs) {
        if (!frame.getClientRects().length) return;
        context ??= new window.AudioContext();
        if (context.state === 'suspended') context.resume();
        freqs.forEach((freq, i) => {
            const osc = context.createOscillator(),
                gain = context.createGain(),
                t = context.currentTime + i * 0.085;
            osc.type = 'triangle';
            osc.frequency.value = freq;
            gain.gain.setValueAtTime(0.085, t);
            gain.gain.exponentialRampToValueAtTime(0.0001, t + 0.18);
            osc.connect(gain).connect(context.destination);
            osc.start(t);
            osc.stop(t + 0.19);
        });
    }
    function display(names = []) {
        const title = names.length > 1 ? names.length + ' 种物品' : names[0] || '等你许愿';
        $('plaque').replaceChildren(node('span', '', title));
        $('plaque').title = names.join('、');
        $('product').replaceChildren(...(names.length ? names.slice(0, 4) : [null]).map(icon));
    }
    function remind() {
        if (!current) return showNotice('');
        if (drawer.hidden)
            return showNotice(first(current.cost) ? '请插入角色卡，确认交换。' : '免费领取也要插入角色卡哦。');
        $('insert').textContent = '请插入角色卡';
        showNotice('按住角色卡，拖入卡槽。');
    }
    function showNotice(s, error = false) {
        $('notice').classList.toggle('error', error);
        $('notice').textContent = s;
        $('notice').hidden = !s;
        fitScreen();
    }

    function fitScreen() {
        const details = $('details');
        const conversation = $('conversation');
        conversation.classList.remove('compact');
        if (details.scrollHeight > details.clientHeight) conversation.classList.add('compact');
        details.scrollTop = current ? details.scrollHeight : 0;
    }
    new window.ResizeObserver(fitScreen).observe($('screen'));

    function showHand(open) {
        drawer.hidden = !open;
        slot.setAttribute('aria-expanded', open);
    }
    function resetCards() {
        release();
        showHand(false);
        cardRack.replaceChildren();
        $('insert').textContent = current ? '插卡确认' : '角色卡插口';
        slot.disabled = !current;
        remind();
    }
    function setBusy(value) {
        busy = value;
        ask.disabled = $('send').disabled = $('history').disabled = $('reset').disabled = value;
        slot.disabled = busy || !current;
    }
    async function respond(text) {
        current = null;
        resetCards();
        setBusy(true);
        $('intro').hidden = true;
        $('conversation').hidden = false;
        $('inputEcho').textContent = text;
        $('answer').textContent = '让我看看…';
        $('details').scrollTop = 0;
        $('terms').replaceChildren();
        $('bin').replaceChildren();
        note(text, 'mine');
        display();
        try {
            const quote = await shop.invokeMethodAsync('Ask', text);
            if (!frame.isConnected) return;
            $('answer').textContent = quote.reply;
            if (quote.products) {
                icons = quote.icons;
                const totals = (items) => Object.fromEntries(items.map((item) => [item.name, item.quantity]));
                const cost = totals(quote.costs), out = totals(quote.products);
                current = { id: quote.id, cost, out };
                display(Object.keys(out));
                term('支付', cost);
                term('获得', out);
                note(quote.reply + '\n' + (countText(cost) || '免费赠送') + ' → ' + countText(out));
            } else note(quote.reply);
            resetCards();
            ask.placeholder = current ? '继续还价，或换种支付方式…' : '还想要点什么？';
            beep(640, 861);
        } catch (error) {
            if (!frame.isConnected) return;
            console.error(error);
            $('answer').textContent = '询价失败，请检查店主配置后再试。';
        } finally {
            setBusy(false);
        }
    }
    $('chat').onsubmit = (e) => {
        e.preventDefault();
        const text = ask.value.trim();
        if (!text || busy || drag) return;
        ask.value = '';
        ask.blur();
        if (current && /^(确认|确认支付|确认交换|成交|付款|领取)[！。!]*$/.test(text)) {
            remind();
            note(text, 'mine');
            note($('notice').textContent);
            return;
        }
        respond(text);
    };

    async function openCards() {
        setBusy(true);
        let result;
        try {
            result = await shop.invokeMethodAsync('ReadCards');
        } catch (error) {
            if (!frame.isConnected) return;
            console.error(error);
            return showNotice('角色卡读取失败，请重新打开卡槽。', true);
        } finally {
            setBusy(false);
        }
        if (!frame.isConnected) return;
        if (result.error) return expire(result.error);
        const actors = result.cards;
        if (!actors.length) {
            resetCards();
            return showNotice('还没有角色，请先创建角色。', true);
        }
        const reopening = !drawer.hidden;
        const scroll = reopening ? cardRack.scrollLeft : 0;
        cardRack.replaceChildren();
        showHand(true);
        if (!reopening) remind();
        const costs = Object.keys(current.cost);
        for (const [index, actor] of actors.entries()) {
            const card = node('div', 'card');
            card.dataset.index = index % 8;
            card.style.setProperty('--seat', index - (actors.length - 1) / 2);
            card.style.setProperty('--order', Math.min(index, 7));
            const face = node('span', 'portrait');
            if (actor.avatar) {
                const img = node('img');
                img.src = actor.avatar;
                img.alt = '';
                img.draggable = false;
                face.append(img);
            } else face.append(node('strong', '', Array.from(actor.name)[0]));
            const holds = node('small');
            const owed = costs.filter((k) => (actor.bag[k] || 0) < current.cost[k]);
            if (costs.length > 2) holds.textContent = owed.length ? '材料不足' : '材料齐全';
            else if (costs.length) {
                for (const k of costs) {
                    const quantity = node('span', owed.includes(k) ? 'short' : '');
                    quantity.append(icon(k), String(actor.bag[k] || 0));
                    holds.append(quantity);
                }
            } else holds.textContent = '免费领取';
            card.setAttribute('aria-label', actor.name + '的角色卡');
            card.setAttribute('role', 'listitem');
            card.title =
                actor.name +
                ' • ' +
                (costs.length ? costs.map((k) => k + ' ×' + (actor.bag[k] || 0)).join('、') : '免费领取');
            const label = node('b');
            label.append(node('span', '', actor.name));
            card.append(face, label, holds);
            card.onpointerdown = (e) => begin(e, actor, card);
            card.onpointermove = move;
            card.onpointerup = finish;
            card.onpointercancel = release;
            card.onlostpointercapture = release;
            cardRack.append(card);
        }
        cardRack.scrollLeft = scroll;
        layoutHand();
        if (!reopening) beep(540, 705);
    }
    new window.IntersectionObserver(([entry]) => {
        if (!entry.isIntersecting) release();
        else if (!drawer.hidden && !busy) openCards();
    }).observe(document.body);

    function layoutHand() {
        const { scrollLeft, scrollWidth, clientWidth, childElementCount } = cardRack;
        if (!clientWidth) return;
        const overflow = scrollWidth - clientWidth;
        $('prev').disabled = scrollLeft < 1;
        $('next').disabled = scrollLeft >= overflow - 1;
        const spacing = scrollWidth / childElementCount;
        cardRack.style.setProperty('--offset', (scrollLeft - overflow / 2) / spacing);
        cardRack.style.setProperty('--spread', Math.max(1.25, (clientWidth / spacing - 1) / 2));
    }
    function slide(direction) {
        cardRack.scrollBy({
            left: direction * cardRack.clientWidth,
            behavior: reduced.matches ? 'instant' : 'smooth',
        });
    }
    $('prev').onclick = () => slide(-1);
    $('next').onclick = () => slide(1);
    cardRack.onscroll = layoutHand;
    new window.ResizeObserver(layoutHand).observe(cardRack);
    cardRack.onwheel = (e) => {
        if (!e.deltaY || cardRack.scrollWidth <= cardRack.clientWidth) return;
        e.preventDefault();
        cardRack.scrollLeft += e.deltaY;
    };
    function copyCard(card) {
        const rect = card.getBoundingClientRect();
        const item = card.cloneNode(true);
        item.classList.add('flying');
        item.removeAttribute('aria-label');
        item.setAttribute('aria-hidden', 'true');
        Object.assign(item.style, {
            width: card.offsetWidth + 'px',
            height: card.offsetHeight + 'px',
            fontSize: window.getComputedStyle(card).fontSize,
            left: rect.left + (rect.width - card.offsetWidth) / 2 + 'px',
            top: rect.top + (rect.height - card.offsetHeight) / 2 + 'px',
        });
        document.body.append(item);
        return item;
    }
    function begin(e, actor, card) {
        if (!e.isPrimary || e.button !== 0 || busy || drag) return;
        card.setPointerCapture(e.pointerId);
        drag = {
            id: e.pointerId,
            actor,
            card,
            startX: e.clientX,
            startY: e.clientY,
            time: e.timeStamp,
            scroll: cardRack.scrollLeft,
        };
        card.classList.add('held');
        slot.classList.add('waiting');
        $('insert').textContent = '请插卡';
        showNotice('按住' + actor.name + '的卡，拖到卡槽再松手。');
    }
    function move(e) {
        if (!drag || drag.id !== e.pointerId) return;
        const x = e.clientX - drag.startX,
            y = e.clientY - drag.startY;
        if (!drag.copy && !drag.scrollOnly) {
            if (Math.hypot(x, y) < 7) return;
            drag.scrollOnly =
                e.pointerType === 'touch' &&
                cardRack.scrollWidth > cardRack.clientWidth &&
                !hits(e) &&
                e.timeStamp - drag.time < 245 &&
                Math.abs(x) > Math.abs(y) * 1.85;
        }
        if (drag.scrollOnly) {
            if (drag.card.classList.contains('held')) {
                drag.card.classList.remove('held');
                slot.classList.remove('waiting');
                remind();
            }
            cardRack.scrollLeft = drag.scroll - x;
            return;
        }
        if (!drag.copy) {
            drag.copy = copyCard(drag.card);
            drag.card.classList.add('dim');
        }
        drag.copy.style.transform = 'translate(' + x + 'px,' + y + 'px) scale(.9) rotate(-4deg)';
        const inside = hits(e);
        if (inside === slot.classList.contains('over')) return;
        slot.classList.toggle('over', inside);
        $('insert').textContent = inside ? '松手插卡' : '请插卡';
        const name = drag.actor.name;
        if (!inside) return showNotice('将' + name + '的卡拖入卡槽。');
        showNotice(first(current.cost) ? '松手，确认' + name + '的交易。' : '松手，送给' + name + '。');
    }
    function hits(e) {
        const r = slot.getBoundingClientRect();
        return e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom;
    }
    function release(e) {
        if (!drag || (e?.pointerId != null && e.pointerId !== drag.id)) return;
        drag.card.classList.remove('dim', 'held');
        drag.copy?.remove();
        slot.classList.remove('waiting', 'over');
        drag = null;
        remind();
    }
    function finish(e) {
        if (!drag || drag.id !== e.pointerId) return;
        if (!drag.copy || !hits(e)) return release();
        const { actor, card, copy } = drag;
        drag.copy = null;
        release();
        insert(actor, card, copy);
    }
    slot.onclick = () => {
        if (busy || !current || drag) return;
        if (drawer.hidden) openCards();
        else resetCards();
    };
    document.addEventListener('click', (e) => {
        if (
            busy ||
            drawer.hidden ||
            drawer.contains(e.target) ||
            slot.contains(e.target) ||
            e.target.closest('#log,#history,#reset,#chat')
        )
            return;
        resetCards();
    });
    function cardAnimation(copy, ok) {
        const r = $('slit').getBoundingClientRect();
        const x = r.left + r.width / 2 - copy.offsetLeft - copy.offsetWidth / 2;
        const y = r.top + r.height / 2 - copy.offsetTop;
        const end =
            'translate(' + x + 'px,' + y + 'px) scale(' + Math.min(1, (r.width / copy.offsetWidth) * 0.84) + ')';
        const keyframes = [
            { transform: copy.style.transform || 'none', clipPath: 'inset(0)', offset: 0 },
            { transform: end, clipPath: 'inset(0)', offset: 0.45 },
            { transform: end, clipPath: 'inset(0)', offset: 0.57 },
            { transform: end + ' translateY(-100%)', clipPath: 'inset(100% 0 0 0)', offset: 1 },
        ];
        copy.style.transformOrigin = 'top center';
        if (!ok) {
            keyframes[3] = { ...keyframes[0], offset: 1 };
            keyframes[2] = { transform: end + ' translateX(6px)', offset: 0.68 };
        }
        return copy.animate(keyframes, {
            duration: reduced.matches ? 1 : ok ? 790 : 630,
            easing: 'ease-in-out',
            fill: 'forwards',
        }).finished;
    }
    function expire(message) {
        current = null;
        resetCards();
        showNotice(message, true);
    }
    async function insert(actor, card, flying) {
        setBusy(true);
        const { id, cost, out } = current;
        card.classList.add('dim');
        $('insert').textContent = '正在读卡';
        showNotice('正在读取' + actor.name + '的角色卡…');
        beep(430, 560);
        let result;
        try {
            result = await shop.invokeMethodAsync('InsertCard', actor.name, id);
            if (!frame.isConnected) return;
            await cardAnimation(flying, !result.error);
        } catch (error) {
            if (!frame.isConnected) return;
            console.error(error);
            return expire('读卡中断，请核对角色背包后重新询价。');
        } finally {
            flying.remove();
            card.classList.remove('dim');
            setBusy(false);
        }
        if (result.error) {
            beep(330, 195);
            if (result.expired) return expire(result.error);
            $('insert').textContent = '请换一张卡';
            showNotice(actor.name + '：' + result.error, true);
            return;
        }
        current = null;
        resetCards();
        $('answer').textContent = actor.name + '已收到物品。';
        $('terms').replaceChildren();
        if (first(cost)) term('已付', cost);
        term('收到', out);
        const line = actor.name + '的背包：' + result.changes;
        $('inputEcho').textContent = '✓ 交易完成';
        showNotice(line);
        dispense(out);
        ask.value = '';
        ask.placeholder = '还想要点什么？';
        note(actor.name + '已成交：' + (countText(cost) || '赠礼') + ' → ' + countText(out) + '\n' + line, 'bill');
        beep(523, 659, 784, 1046);
    }
    function dispense(items) {
        const batch = node('div', 'delivery');
        const names = Object.keys(items);
        batch.append(...names.slice(0, 4).map(icon));
        if (names.length === 1) batch.append(node('b', '', '×' + items[names[0]]));
        else if (names.length > 4) batch.append(node('b', '', '+' + (names.length - 4)));
        $('bin').replaceChildren(batch);
        const fade = batch.animate([{ opacity: 1 }, { opacity: 0 }], {
            delay: reduced.matches ? 1300 : 1480,
            duration: reduced.matches ? 1 : 1650,
            easing: 'ease-in-out',
            fill: 'forwards',
        });
        fade.onfinish = () => batch.remove();
    }
    $('history').onclick = () => {
        if (!lines.childElementCount) note('你好呀！今天想要点什么？');
        $('log').showModal();
        lines.scrollTop = lines.scrollHeight;
    };
    $('close').onclick = () => $('log').close();
    $('log').onclick = (e) => {
        if (e.target === $('log')) $('log').close();
    };
    $('reset').onclick = async () => {
        if (drag || busy) return;
        setBusy(true);
        try {
            await shop.invokeMethodAsync('Reset');
            current = null;
            icons = {};
            resetCards();
            ask.value = '';
            ask.placeholder = initialPlaceholder;
            lines.replaceChildren();
            $('inputEcho').textContent = '';
            $('answer').textContent = '';
            $('terms').replaceChildren();
            $('bin').replaceChildren();
            $('conversation').hidden = true;
            $('intro').hidden = false;
            display();
        } finally {
            setBusy(false);
        }
    };
    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape' && !busy && !$('log').open) resetCards();
    });
    window.addEventListener('blur', release);
    window.addEventListener('pagehide', () => context?.close());
    display();
}
