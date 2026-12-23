using System;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;

namespace Alife.Foundation;

public partial class AlifeUtility
{
    /// <summary>
    /// 通过 HttpClient 获取报文内容字符串
    /// </summary>
    /// <param name="url">请求地址</param>
    /// <param name="timeout">超时时间，默认 30 秒</param>
    /// <returns>响应内容字符串</returns>
    public static async Task<string> FetchStringAsync(string url, TimeSpan? timeout = null)
    {
        //应用镜像替换
        url = AlifeMirror.TransformUrl(url);

        //伪装用户
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

        //设置超时
        using var httpClient = timeout.HasValue ? new HttpClient { Timeout = timeout.Value } : new HttpClient();
        using var response = await httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync();
    }

    public static bool IsValidDll(string path, out string name)
    {
        name = "";
        try
        {
            AssemblyName assemblyName = AssemblyName.GetAssemblyName(path);
            name = assemblyName.Name ?? "";
            return string.IsNullOrEmpty(name) == false;
        }
        catch
        {
            return false;
        }
    }
    public static void SafeInvoke(Action action)
    {
        try
        {
            action.Invoke();
        }
        catch (Exception e)
        {
            AlifeLog.LogError(e);
        }
    }
    public static async Task SafeInvokeAsync(Func<Task> task)
    {
        try
        {
            await task();
        }
        catch (Exception e)
        {
            AlifeLog.LogError(e);
        }
    }
}