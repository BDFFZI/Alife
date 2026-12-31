using System.Drawing;
using System.Numerics;

namespace Alife.Function.DeskPet;

/// <summary>以 IDeskPet.GetPosition() 返回的中心为原点，单位为屏幕物理像素。</summary>
public interface IDeskPetBody
{
    RectangleF BodyBounds { get; }
    Vector2 FootOffset
    {
        get
        {
            RectangleF body = BodyBounds;
            return new(body.Left + body.Width / 2, body.Bottom);
        }
    }
}
