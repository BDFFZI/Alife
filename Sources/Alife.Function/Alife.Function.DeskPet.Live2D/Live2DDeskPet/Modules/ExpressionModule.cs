using System;
using System.Linq;
using System.Threading;

namespace Alife.Function.DeskPet;

public class ExpressionModule : IPetModule, IDisposable
{
    public string JsCode => @"
messageBus.on('expression', (msg) => model.expression(msg.id));
messageBus.on('motion', (msg) => model.motion(msg.group, msg.index, PIXI.live2d.MotionPriority.FORCE));
";

    public void PlayExpression(string? id)
    {
        bridge.SendMessage("expression", new { id });
        revertTimer?.Change(3000, Timeout.Infinite);
    }

    public void PlayMotion(string group, int index)
    {
        bridge.SendMessage("motion", new { group, index });
    }

    readonly PetWindow bridge;
    readonly Timer? revertTimer;

    public ExpressionModule(PetWindow bridge, PetModelMetadata metadata)
    {
        this.bridge = bridge;
        if (metadata.Expressions.Count != 0)
        {
            string id = metadata.Expressions.First();
            revertTimer = new Timer(_ => bridge.SendMessage("expression", new { id }));
        }
    }

    public void Dispose() => revertTimer?.Dispose();
}
