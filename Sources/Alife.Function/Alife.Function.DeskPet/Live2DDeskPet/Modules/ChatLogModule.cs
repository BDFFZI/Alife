using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Alife.Foundation;
using Alife.Framework;
using Alife.Function.ChatWindow;
using ChatMessage = Alife.Function.ChatWindow.ChatMessage;

namespace Alife.Function.DeskPet;

/// <summary>桌宠聊天记录：悬停右下角图标时在桌宠窗口内浮出半透明聊天记录，滚轮翻阅。</summary>
public class ChatLogModule : IPetModule, IAsyncDisposable
{
    public string CssCode => """
        #chatlog-trigger {
            position:fixed; right:12px; bottom:122px;
            width:22px; height:22px;
            padding:0; border:none; background:none;
            appearance:none; -webkit-appearance:none; outline:none;
            color:#fff; opacity:0.32;
            display:flex; align-items:center; justify-content:center;
            cursor:pointer; z-index:2060;
            filter:drop-shadow(0 1px 2px rgba(0,0,0,0.55));
            transition:opacity 0.16s ease, transform 0.16s ease;
        }
        #chatlog-trigger:hover { opacity:0.9; transform:scale(1.08); }
        body.chatlog-open #chatlog-trigger { opacity:0; pointer-events:none; }
        body.chatlog-open #input-container,
        body.chatlog-open #input-toggle-btn,
        body.chatlog-open .pet-item {
            opacity:0 !important; pointer-events:none !important;
        }
        @media (hover: none) {
            #chatlog-trigger { opacity:0.6; }
        }

        #chatlog-panel {
            position:fixed; left:10px; right:10px; top:52px; bottom:12px;
            display:flex; flex-direction:column; overflow:hidden;
            border-radius:14px;
            background:rgba(12,15,20,0.78);
            border:1px solid rgba(255,255,255,0.14);
            box-shadow:0 8px 24px rgba(0,0,0,0.22);
            color:#f2f4f8;
            z-index:2150;
            opacity:0; visibility:hidden; pointer-events:none;
            transform:translateY(6px);
            transition:opacity 0.18s ease, transform 0.18s ease;
        }
        #chatlog-panel.is-open {
            opacity:1; visibility:visible; pointer-events:auto;
            transform:none;
        }
        #chatlog-header {
            flex:0 0 auto;
            display:flex; align-items:center; gap:6px;
            padding:9px 12px;
            border-bottom:1px solid rgba(255,255,255,0.1);
            font-size:12px; font-weight:600; letter-spacing:0.5px;
        }
        #chatlog-character {
            margin-left:auto; font-weight:400;
            color:rgba(255,255,255,0.5);
        }
        #chatlog-body {
            flex:1 1 auto;
            overflow-y:auto; overscroll-behavior:contain;
            padding:10px 12px 14px;
            scrollbar-width:thin;
        }
        #chatlog-body::-webkit-scrollbar { width:4px; }
        #chatlog-body::-webkit-scrollbar-thumb {
            background:rgba(255,255,255,0.2); border-radius:4px;
        }
        #chatlog-empty {
            margin-top:64px; text-align:center;
            color:rgba(255,255,255,0.4); font-size:12px;
        }
        .chatlog-row { display:flex; width:100%; margin-bottom:10px; }
        .chatlog-row.user { justify-content:flex-end; }
        .chatlog-bubble {
            max-width:88%; padding:7px 10px;
            border-radius:10px;
            font-size:13px; line-height:1.55;
            white-space:pre-wrap; overflow-wrap:break-word;
        }
        .chatlog-row.ai .chatlog-bubble {
            background:rgba(255,255,255,0.09);
            border:1px solid rgba(255,255,255,0.08);
            border-bottom-left-radius:4px;
        }
        .chatlog-row.user .chatlog-bubble {
            background:rgba(118,178,255,0.24);
            border-bottom-right-radius:4px;
        }
        .chatlog-typing {
            display:flex; align-items:center; gap:5px;
            margin-top:5px; font-size:11px;
            color:rgba(255,255,255,0.45);
        }
        .chatlog-typing::before {
            content:''; width:5px; height:5px; border-radius:50%;
            background:currentColor;
            animation:chatlog-blink 1s infinite ease-in-out;
        }
        @keyframes chatlog-blink {
            0%, 100% { opacity:0.25; }
            50% { opacity:1; }
        }
        """;
    public string HtmlCode => """
        <button type='button' id='chatlog-trigger' aria-label='聊天记录'>
            <svg viewBox='0 0 24 24' width='19' height='19' fill='none'
                 stroke='currentColor' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'>
                <circle cx='12' cy='12' r='8'/>
                <path d='M12 7.5V12l3 1.8'/>
            </svg>
        </button>
        <div id='chatlog-panel'>
            <div id='chatlog-header'>
                <span>聊天记录</span>
                <span id='chatlog-character'></span>
            </div>
            <div id='chatlog-body'>
                <div id='chatlog-empty'>暂无聊天信息</div>
                <div id='chatlog-list'></div>
            </div>
        </div>
        """;
    public string JsCode => """
        (function() {
            var trigger = document.getElementById('chatlog-trigger');
            var panel = document.getElementById('chatlog-panel');
            var body = document.getElementById('chatlog-body');
            var list = document.getElementById('chatlog-list');
            var empty = document.getElementById('chatlog-empty');
            var character = document.getElementById('chatlog-character');
            var rows = [];
            var stickToBottom = true;
            var isInside = false;
            var isOpen = false;
            var closeTimer = null;
            var isTouch = window.matchMedia('(hover: none)').matches;
            var pinned = false;

            function atBottom() {
                return body.scrollHeight - body.scrollTop - body.clientHeight < 24;
            }
            function scrollToBottom() {
                body.scrollTop = body.scrollHeight;
            }
            body.addEventListener('scroll', function() {
                stickToBottom = atBottom();
            });

            function createRow(message) {
                var row = document.createElement('div');
                row.className = 'chatlog-row ' + (message.user ? 'user' : 'ai');
                var bubble = document.createElement('div');
                bubble.className = 'chatlog-bubble';
                var text = document.createElement('span');
                text.className = 'chatlog-text';
                text.textContent = message.text || '';
                bubble.appendChild(text);
                var typing = document.createElement('div');
                typing.className = 'chatlog-typing';
                typing.textContent = '输入中';
                typing.style.display = message.inputting ? 'flex' : 'none';
                bubble.appendChild(typing);
                row.appendChild(bubble);
                return row;
            }

            function renderHistory(message) {
                var oldScroll = body.scrollTop;
                var wasAtBottom = stickToBottom;
                character.textContent = message.character || '';
                rows = [];
                list.textContent = '';
                if (!message.messages || message.messages.length === 0) {
                    empty.style.display = 'block';
                } else {
                    empty.style.display = 'none';
                    for (var i = 0; i < message.messages.length; i++) {
                        var row = createRow(message.messages[i]);
                        list.appendChild(row);
                        rows.push(row);
                    }
                }
                if (wasAtBottom) scrollToBottom();
                else body.scrollTop = oldScroll;
            }

            function updateMessage(message) {
                var row = rows[message.index];
                if (!row) return;
                row.querySelector('.chatlog-text').textContent = message.text || '';
                row.querySelector('.chatlog-typing').style.display = message.inputting ? 'flex' : 'none';
                if (stickToBottom) scrollToBottom();
            }

            messageBus.on('chatlog_history', renderHistory);
            messageBus.on('chatlog_update', updateMessage);

            function setOpen(open) {
                if (open === isOpen) return;
                isOpen = open;
                document.body.classList.toggle('chatlog-open', open);
                panel.classList.toggle('is-open', open);
                if (open && stickToBottom) scrollToBottom();
                postMessage({type:'chatlog_visible', open:open});
            }
            function inside(target) {
                return trigger.contains(target) || panel.contains(target);
            }
            function refresh(next) {
                if (pinned) next = true;
                if (next === isInside) return;
                isInside = next;
                clearTimeout(closeTimer);
                if (next) setOpen(true);
                else closeTimer = setTimeout(function() { setOpen(false); }, 120);
            }

            document.addEventListener('pointermove', function(e) {
                refresh(inside(e.target));
            });
            messageBus.on('pointer_at', function(msg) {
                var x = msg.sx - window.screenX;
                var y = msg.sy - window.screenY;
                var visible = x >= 0 && y >= 0 && x <= window.innerWidth && y <= window.innerHeight;
                var target = visible ? document.elementFromPoint(x, y) : null;
                refresh(!!(target && target.closest('#chatlog-trigger, #chatlog-panel')));
            });
            document.addEventListener('pointerleave', function() {
                if (pinned == false) refresh(false);
            });
            window.addEventListener('blur', function() {
                if (pinned == false) refresh(false);
            });

            trigger.addEventListener('click', function() {
                if (isTouch == false) return;
                pinned = !pinned;
                clearTimeout(closeTimer);
                isInside = pinned;
                setOpen(pinned);
            });
            document.addEventListener('click', function(e) {
                if (isTouch == false) return;
                if (pinned && !inside(e.target)) {
                    pinned = false;
                    isInside = false;
                    clearTimeout(closeTimer);
                    setOpen(false);
                }
            });

            panel.addEventListener('wheel', function(e) {
                body.scrollTop += e.deltaMode === 1 ? e.deltaY * 16 : e.deltaY;
                e.preventDefault();
                e.stopPropagation();
            }, {passive: false});
            postMessage({type:'chatlog_ready'});
        })();
        """;

    public ChatLogModule(PetWindow bridge, Character character)
    {
        this.bridge = bridge;
        this.character = character;

        bridge.OnMessage += OnBridgeMessage;
        ChatMessageStatistics.MessageChanged += OnMessageChanged;
        renderLoopTask = RenderLoopAsync(cancellationTokenSource.Token);
    }

    public async ValueTask DisposeAsync()
    {
        bool alreadyDisposed;
        lock (lifecycleLock)
        {
            alreadyDisposed = isDisposed;
            isDisposed = true;
        }
        if (alreadyDisposed)
            return;

        ChatMessageStatistics.MessageChanged -= OnMessageChanged;
        bridge.OnMessage -= OnBridgeMessage;
        await cancellationTokenSource.CancelAsync();
        if (renderLoopTask != null)
            await renderLoopTask;

        cancellationTokenSource.Dispose();
        wakeSignal.Dispose();
    }

    void OnBridgeMessage(string type, JsonElement data)
    {
        if (type == "chatlog_ready")
        {
            lock (lifecycleLock)
            {
                if (isDisposed)
                    return;
                isOpen = false;
            }
            return;
        }

        if (type != "chatlog_visible")
            return;

        bool open = data.GetProperty("open").GetBoolean();
        lock (lifecycleLock)
        {
            if (isDisposed)
                return;
            isOpen = open;
            if (open)
                forceHistory = true;
        }
        if (open)
            Wake();
    }

    /// <summary>
    /// 消息回调按 chunk 触发，直接逐条推送会反复生成整段流式文本；
    /// 这里合并到固定节拍，并且只在消息条数变化时重发全量，其余只更新最后一条。
    /// </summary>
    void OnMessageChanged(string name)
    {
        if (name != character.Name)
            return;

        lock (lifecycleLock)
        {
            if (isDisposed || isOpen == false)
                return;
            if (Interlocked.Exchange(ref isMessageDirty, 1) == 0)
                wakeSignal.Release();
        }
    }

    void Wake()
    {
        if (Interlocked.Exchange(ref isMessageDirty, 1) == 0)
            wakeSignal.Release();
    }

    async Task RenderLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (cancellationToken.IsCancellationRequested == false)
            {
                await wakeSignal.WaitAsync(cancellationToken);
                await Task.Delay(MessageRenderIntervalMs, cancellationToken);
                Interlocked.Exchange(ref isMessageDirty, 0);
                SendMessages();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            AlifeLog.LogError(e);
        }
    }

    void SendMessages()
    {
        lock (lifecycleLock)
        {
            if (isDisposed || isOpen == false)
                return;
        }

        List<ChatMessage> messages = ChatMessageStatistics.GetMessages(character.Name);
        ChatMessage[] snapshot;
        lock (messages)
            snapshot = messages.ToArray();

        ChatMessage? first = snapshot.Length == 0 ? null : snapshot[0];
        if (forceHistory || snapshot.Length != lastMessageCount || ReferenceEquals(first, lastFirstMessage) == false)
        {
            forceHistory = false;
            lastMessageCount = snapshot.Length;
            lastFirstMessage = first;
            bridge.SendMessage("chatlog_history", new {
                character = character.Name,
                messages = snapshot.Select(message => new {
                    user = message.IsUser,
                    text = message.Content,
                    inputting = message.IsInputting,
                }).ToArray(),
            });
        }
        else
        {
            if (snapshot.Length == 0)
                return;

            int index = snapshot.Length - 1;
            ChatMessage last = snapshot[index];
            bridge.SendMessage("chatlog_update", new {
                index,
                text = last.Content,
                inputting = last.IsInputting,
            });
        }
    }

    const int MessageRenderIntervalMs = 60;
    readonly PetWindow bridge;
    readonly Character character;
    readonly CancellationTokenSource cancellationTokenSource = new();
    readonly SemaphoreSlim wakeSignal = new(0, 1);
    readonly object lifecycleLock = new();
    Task? renderLoopTask;
    ChatMessage? lastFirstMessage;
    int lastMessageCount = -1;
    int isMessageDirty;
    bool isDisposed;
    bool isOpen;
    volatile bool forceHistory;
}
