using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Alife.Function.QChat;

enum OfficialFileType { Image = 1, Voice = 3, File = 4 }

sealed class OfficialBotApi(string appId, string clientSecret, HttpClient http, ILogger logger)
{
    public string AccessToken { get; private set; } = "";

    public async Task<JsonElement> RequestAsync(string path, object? body, CancellationToken cancellationToken)
    {
        await refresh.WaitAsync(cancellationToken);
        try
        {
            if (DateTime.UtcNow >= refreshAt)
            {
                using HttpRequestMessage auth = new(HttpMethod.Post, "app/getAppAccessToken")
                {
                    Content = JsonContent.Create(new { appId, clientSecret })
                };
                JsonElement token = await SendAsync(auth, cancellationToken);
                AccessToken = token.GetProperty("access_token").GetString()!;
                int seconds = int.Parse(token.GetProperty("expires_in").ToString());
                refreshAt = DateTime.UtcNow.AddSeconds(seconds - Math.Min(180, seconds / 2));
            }
        }
        finally
        {
            refresh.Release();
        }

        using HttpRequestMessage request = new(body == null ? HttpMethod.Get : HttpMethod.Post, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("QQBot", AccessToken);
        if (body != null)
            request.Content = JsonContent.Create(body);
        return await SendAsync(request, cancellationToken);
    }

    public async Task SendMarkdownAsync(string path, Dictionary<string, object> payload, string content,
        List<string> labels, CancellationToken cancellationToken)
    {
        payload["msg_type"] = 2;
        payload["markdown"] = new { content };
        if (labels.Count > 0)
        {
            if (labels.Count > 25)
                throw new ArgumentException("一条 QQ 消息最多包含 25 个按钮。");

            // 指令按钮直接触发用户消息，按钮文字与实际发送的内容保持一致。
            IEnumerable<object> rows = labels.Select((label, index) => new
            {
                id = (index + 1).ToString(),
                render_data = new { label, visited_label = label, style = 1 },
                action = new { type = 2, permission = new { type = 2 }, data = label, enter = true, unsupport_tips = "请手动输入选项" }
            }).Chunk(5).Select(buttons => new { buttons });
            payload["keyboard"] = new { content = new { rows } };
        }

        try
        {
            await RequestAsync(path, payload, cancellationToken);
        }
        catch (OfficialBotException error) when (error.IsFormatRejection(labels.Count > 0))
        {
            // 仅在平台明确拒绝富文本时重发，保留同一条消息的回复 ID 和序号。
            logger.LogWarning(error, "QQ 拒绝富文本消息，改用文字发送");
            payload.Remove("keyboard");
            payload.Remove("markdown");
            payload["msg_type"] = 0;
            payload["content"] = labels.Count == 0 ? content : $"{content}\n选项：{string.Join(" / ", labels)}";
            await RequestAsync(path, payload, cancellationToken);
        }
    }

    public async Task<string> UploadAsync(string path, OfficialFileType kind, string content, string? name, CancellationToken cancellationToken)
    {
        Dictionary<string, object> upload = new()
        {
            ["file_type"] = (int)kind,
            ["srv_send_msg"] = false
        };
        if (name != null)
            upload["file_name"] = name;
        if (content.StartsWith("base64://", StringComparison.Ordinal))
            upload["file_data"] = content["base64://".Length..];
        else if (Uri.TryCreate(content, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https")
            upload["url"] = content;
        else
            upload["file_data"] = await File.ReadAllBytesAsync(content, cancellationToken);

        JsonElement result = await RequestAsync($"{path}/files", upload, cancellationToken);
        return result.GetProperty("file_info").GetString()!;
    }

    readonly SemaphoreSlim refresh = new(1, 1);
    DateTime refreshAt;

    async Task<JsonElement> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
        JsonElement result = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        if (result.TryGetProperty("code", out JsonElement code) && code.ToString() != "0")
        {
            string detail = result.TryGetProperty("err_code", out JsonElement errorCode) ? errorCode.ToString() : "";
            string message = result.TryGetProperty("message", out JsonElement reason) ? reason.ToString() : "";
            throw new OfficialBotException(code.ToString(), detail, message, (int)response.StatusCode);
        }
        response.EnsureSuccessStatusCode();
        return result;
    }

    sealed class OfficialBotException(string code, string detail, string reason, int status)
        : HttpRequestException($"QQ 官方机器人接口错误 {code}{(detail.Length > 0 ? $"/{detail}" : "")}（HTTP {status}）" +
            (code == "40034105" || detail == "40034105" ? "，没有主动发送权限，请先私聊机器人。" : ""))
    {
        public bool IsFormatRejection(bool hasButtons)
        {
            if (status >= 500 || code == "40034105" || detail == "40034105")
                return false;
            if (code is "50056" or "40034090" || detail is "50056" or "40034090")
                return true;
            return hasButtons && (reason.Contains("keyboard", StringComparison.OrdinalIgnoreCase) || reason.Contains("按钮"));
        }
    }
}
