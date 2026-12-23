using System;
using Alife.Framework;
using Microsoft.AspNetCore.Components;

namespace Alife.Function.MessageRendering;

public static class MessageDisplay
{
    public static event Action? Changed;

    public static MessageRendererAttribute? Renderer => Active?.Attribute as MessageRendererAttribute;
    public static Type? DocumentView => Active?.ImplementationType;

    public static MarkupString? Format(ChatMessage message, ChatActivity? activity) =>
        Renderer?.Format(message, activity);

    [InitializeOnLoad]
    public static void Initialize(ExtensionSystem system, StorageSystem storageSystem)
    {
        extensions = system;
        storage = storageSystem;
        ShowRawMessages = storage.GetObject(RawMessagesKey, false);
        system.RegistrationsChanged += Refresh;
        Refresh();
    }

    [UninitializeOnUnload]
    public static void Uninitialize()
    {
        extensions.RegistrationsChanged -= Refresh;
        registration = null;
        Changed = null;
    }

    internal static bool CanFormat => registration != null;
    internal static bool ShowRawMessages { get; private set; }

    internal static void SetShowRawMessages(bool raw)
    {
        storage.SetObject(RawMessagesKey, raw);
        ShowRawMessages = raw;
        Changed?.Invoke();
    }

    // 保留原有用户的阅读偏好。
    const string RawMessagesKey = "Settings/ChatWindow/Raw";
    static ExtensionSystem extensions = null!;
    static StorageSystem storage = null!;
    static ExtensionRegistration? registration;
    static ExtensionRegistration? Active => ShowRawMessages ? null : registration;

    static void Refresh()
    {
        ExtensionRegistration? next = extensions.GetEnabledRegistration<MessageRendererAttribute>(MessageRendererAttribute.RendererId);
        if (registration?.ImplementationType == next?.ImplementationType)
            return;
        registration = next;
        Changed?.Invoke();
    }
}
