using System.Threading.Tasks;
using Alife.Framework;
using Alife.Function.FunctionCaller;

namespace Alife.Function.TableGame;

public abstract class TableGameService(XmlFunctionCaller functionCaller, GameTable table, int playerCount) : ChatBehaviour
{
    internal GameTable Table => table;
    internal int PlayerCount => playerCount;
    internal string GameName => ModuleSystem.GetModuleAttribute(GetType())!.Name;

    protected override Task OnAwake()
    {
        functionCaller.RegisterHandlerWithoutDocument(new XmlHandler(this), cancellationToken: DestroyCancellationToken);
        TableRooms.Register(this, functionCaller);
        return Task.CompletedTask;
    }

    protected override Task OnStart()
    {
        TableRooms.Start(this);
        return Task.CompletedTask;
    }

    protected override Task OnDestroy()
    {
        TableRooms.Unregister(this);
        return Task.CompletedTask;
    }
}
