using System;
using System.ComponentModel;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.Unturned;

public class UnturnedConfig
{
    [Description("本机 Unturned 分身接口地址")]
    public string BaseAddress { get; set; } = "http://127.0.0.1:28741/";

    [Description("本机 Unturned 分身接口的访问令牌")]
    public string Token { get; set; } = "";
}

[Module("Unturned 陪玩", "读取本机测试服分身状态并控制分身行动。",
    defaultCategory: "Alife 官方/创意娱乐")]
public class UnturnedModule(XmlFunctionCaller functionCaller, Interactor<UnturnedModule> interactor)
    : ChatBehaviour, IConfigurable<UnturnedConfig>
{
    public UnturnedConfig Configuration { get; set; } = new();

    [XmlFunction(FunctionMode.OneShot)]
    [Description("读取 Unturned 分身的坐标、饥饿和水分")]
    public Task ReadUnturnedState() => Send(HttpMethod.Get, "state");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("列出当前 Unturned 世界中的玩家和分身名称")]
    public Task ListUnturnedPlayers() => Send(HttpMethod.Get, "players");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("让 Unturned 分身沿当前朝向前进两秒，并读取移动后的状态")]
    public Task MoveUnturnedForward() => Send(HttpMethod.Post, "move-forward");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("拾取分身两米内最近的一瓶水")]
    public Task PickUpUnturnedWater() => Send(HttpMethod.Post, "pick-up-water");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("让 Unturned 分身喝掉背包里的一瓶水并读取结果")]
    public Task DrinkUnturnedWater() => Send(HttpMethod.Post, "drink-water");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("让 Unturned 分身靠近同一世界中指定名字的角色，最多尝试三十秒")]
    public Task FollowUnturnedCharacter(string target) =>
        Send(HttpMethod.Post, "follow?target=" + Uri.EscapeDataString(target));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("读取分身周围的世界：玩家、地面物品、车辆和储物箱")]
    public Task InspectUnturnedWorld(float radius = 100) =>
        Send(HttpMethod.Get, "world?radius=" + Format(radius) + "&limit=100");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("列出地图地点及坐标，用于选择要探索或搜刮的城镇")]
    public Task ListUnturnedLocations() => Send(HttpMethod.Get, "locations");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("列出分身附近的采集资源，例如可采集的灌木和蘑菇")]
    public Task ListUnturnedResources(float radius = 60) =>
        Send(HttpMethod.Get, "resources?radius=" + Format(radius) + "&limit=100");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("启动跟随任务并同步蹲伏。policy=Auto 自动战斗，Evade 优先逃跑，Ignore 忽略威胁")]
    public Task StartUnturnedFollow(string target, float seconds = 30, string policy = "Auto") =>
        Send(HttpMethod.Post, "job/follow?target=" + Uri.EscapeDataString(target) +
            "&seconds=" + Format(seconds) + "&policy=" + Uri.EscapeDataString(policy));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("处理附近威胁。policy=Auto 自动战斗，policy=Evade 优先逃跑")]
    public Task StartUnturnedDefend(string policy = "Auto", float seconds = 20) =>
        Send(HttpMethod.Post, "job/defend?policy=" + Uri.EscapeDataString(policy) +
            "&seconds=" + Format(seconds));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("在指定半径内自由探索、搜刮地面物品，并在需要时吃喝")]
    public Task StartUnturnedExplore(float radius = 60, float seconds = 120,
        string policy = "Auto") =>
        Send(HttpMethod.Post, "job/explore?radius=" + Format(radius) +
            "&seconds=" + Format(seconds) + "&policy=" + Uri.EscapeDataString(policy));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("采集最近的可采集资源；导航失败会自动换下一个目标")]
    public Task StartUnturnedForage(float radius = 100) =>
        Send(HttpMethod.Post, "job/forage?radius=" + Format(radius));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("完整搜刮指定地点半径内的地面物品")]
    public Task StartUnturnedSweepCity(string city, float radius = 160) =>
        Send(HttpMethod.Post, "job/sweep-city?city=" + Uri.EscapeDataString(city) +
            "&radius=" + Format(radius));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("用输出物品 ID 启动制作任务")]
    public Task StartUnturnedCraft(ushort outputId, bool all = false) =>
        Send(HttpMethod.Post, "job/craft?output=" +
            outputId.ToString(CultureInfo.InvariantCulture) +
            "&all=" + (all ? "true" : "false"));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("走向并驾驶指定实例 ID 的车辆，持续指定秒数")]
    public Task StartUnturnedDrive(uint instanceId, float seconds = 5, float steering = 0) =>
        Send(HttpMethod.Post, "job/drive?instance=" +
            instanceId.ToString(CultureInfo.InvariantCulture) +
            "&seconds=" + Format(seconds) + "&steering=" + Format(steering));

    [XmlFunction(FunctionMode.OneShot)]
    [Description("读取当前分身任务的状态和结果；启动任务后用它轮询")]
    public Task ReadUnturnedJob() => Send(HttpMethod.Get, "job");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("吃掉背包里的一份食物")]
    public Task EatUnturnedFood() => Send(HttpMethod.Post, "eat-food");

    [XmlFunction(FunctionMode.OneShot)]
    [Description("使用背包里的医疗物品治疗")]
    public Task UseUnturnedMedical() => Send(HttpMethod.Post, "use-medical");

    protected override Task OnAwake()
    {
        XmlHandler handler = new(this) { Description = "Unturned 分身控制" };
        functionCaller.RegisterHandler(handler, DocumentMode.Explicit, DestroyCancellationToken);
        return Task.CompletedTask;
    }

    protected override Task OnDestroy()
    {
        client.Dispose();
        return Task.CompletedTask;
    }

    readonly HttpClient client = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    {
        Timeout = TimeSpan.FromSeconds(40)
    };

    static string Format(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    async Task Send(HttpMethod method, string path)
    {
        if (string.IsNullOrWhiteSpace(Configuration.Token))
            throw new InvalidOperationException("请先配置 Unturned 分身的访问令牌。");

        using HttpRequestMessage request = new(method, new Uri(new Uri(Configuration.BaseAddress), path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Configuration.Token);
        using HttpResponseMessage response = await client.SendAsync(request, DestroyCancellationToken);
        response.EnsureSuccessStatusCode();
        interactor.Poke(await response.Content.ReadAsStringAsync(DestroyCancellationToken));
    }
}


