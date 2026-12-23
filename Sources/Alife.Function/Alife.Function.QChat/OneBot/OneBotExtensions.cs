using System.Collections.Generic;
using System.Threading.Tasks;

namespace Alife.Function.QChat;

/// <summary>
/// OneBot v11 消息与文件查询。
/// </summary>
public static class OneBotExtensions
{
    /// <summary>
    /// 获取私聊文件下载链接。
    /// </summary>
    public static async Task<OneBotFile?> GetPrivateFileUrl(this IOneBotApi client, string fileId)
    {
        return await client.CallActionAsync<OneBotFile>("get_private_file_url", new { file_id = fileId });
    }
    internal static Task<OneBotFile?> GetPrivateFileUrl(this IOneBotApi client, long userId, string fileId, string fileHash) =>
        client.CallActionAsync<OneBotFile>("get_private_file_url", new { user_id = userId, file_id = fileId, file_hash = fileHash });

    /// <summary>
    /// 获取群文件下载链接。
    /// </summary>
    public static async Task<OneBotFile?> GetGroupFileUrl(this IOneBotApi client, long groupId, string fileId)
    {
        return await client.CallActionAsync<OneBotFile>("get_group_file_url", new { group_id = groupId, file_id = fileId });
    }
    /// <summary>
    /// 根据消息 ID 获取消息详情。
    /// </summary>
    public static async Task<OneBotMessageEvent?> GetMessage(this IOneBotApi client, long messageId)
    {
        return await client.CallActionAsync<OneBotMessageEvent>("get_msg", new { message_id = messageId });
    }
    /// <summary>
    /// 获取合并转发消息详情。
    /// </summary>
    public static async Task<List<OneBotForwardMessage>?> GetForwardMessage(this IOneBotApi client, string forwardId)
    {
        OneBotForwardData? data = await client.CallActionAsync<OneBotForwardData>("get_forward_msg", new { id = forwardId });
        return data?.Messages;
    }
    /// <summary>
    /// 获取群聊天记录。SnowLuma 使用带符号的 message_id 作为翻页锚点，省略时从最新消息开始。
    /// </summary>
    public static async Task<List<OneBotMessageEvent>?> GetGroupMsgHistory(this IOneBotApi client, long groupId, long? messageId = null, int count = 20)
    {
        object parameters = messageId.HasValue
            ? new { group_id = groupId, message_id = messageId.Value, count }
            : new { group_id = groupId, count };
        OneBotGroupHistoryData? data = await client.CallActionAsync<OneBotGroupHistoryData>("get_group_msg_history", parameters);
        return data?.Messages;
    }
}
