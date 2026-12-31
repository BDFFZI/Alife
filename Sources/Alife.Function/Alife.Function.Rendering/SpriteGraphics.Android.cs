#if ANDROID
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Android.Opengl;
using Java.Nio;
using static Android.Opengl.GLES20;

namespace Alife.Function.Rendering;

sealed class SpriteGraphics : IDisposable
{
    public SpriteGraphics()
    {
        int vertex = Compile(GlVertexShader, """
            attribute vec2 corner;
            uniform vec4 region;
            varying vec2 uv;
            void main() {
                uv = region.xy + corner * region.zw;
                gl_Position = vec4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0, 1.0);
            }
            """);
        int fragment = Compile(GlFragmentShader, """
            precision mediump float;
            uniform sampler2D image;
            varying vec2 uv;
            void main() { gl_FragColor = texture2D(image, uv); }
            """);
        GlAttachShader(program, vertex);
        GlAttachShader(program, fragment);
        GlLinkProgram(program);
        GlDeleteShader(vertex);
        GlDeleteShader(fragment);
        int[] linked = new int[1];
        GlGetProgramiv(program, GlLinkStatus, linked, 0);
        if (linked[0] == 0) throw new InvalidOperationException(GlGetProgramInfoLog(program));
        GlUseProgram(program);
        region = GlGetUniformLocation(program, "region");
        int corner = GlGetAttribLocation(program, "corner");
        vertices.Put([0, 0, 1, 0, 0, 1, 1, 1]);
        vertices.Position(0);
        GlVertexAttribPointer(corner, 2, GlUnsignedByte, false, 0, vertices);
        GlEnableVertexAttribArray(corner);
        GlEnable(GlBlend);
        GlBlendFunc(GlOne, GlOneMinusSrcAlpha);
    }

    public void Draw(Sprite sprite, Rectangle bounds)
    {
        SpriteTexture texture = sprite.Texture;
        if (images.TryGetValue(texture, out Image? image) == false)
        {
            int[] id = new int[1];
            GlGenTextures(1, id, 0);
            image = new(id);
            images.Add(texture, image);
            GlBindTexture(GlTexture2d, id[0]);
            GlTexParameteri(GlTexture2d, GlTextureMinFilter, GlLinear);
            GlTexParameteri(GlTexture2d, GlTextureMagFilter, GlLinear);
            GlTexParameteri(GlTexture2d, GlTextureWrapS, GlClampToEdge);
            GlTexParameteri(GlTexture2d, GlTextureWrapT, GlClampToEdge);
            GlTexImage2D(GlTexture2d, 0, GlRgba, texture.Width, texture.Height, 0, GlRgba, GlUnsignedByte, null);
        }
        else GlBindTexture(GlTexture2d, image.Id[0]);
        if (image.Version != texture.Version)
        {
            lock (texture.Pixels)
            {
                glTexSubImage2D(GlTexture2d, 0, 0, 0, texture.Width, texture.Height, GlRgba, GlUnsignedByte, texture.Pixels);
                image.Version = texture.Version;
            }
        }
        Rectangle rect = sprite.Source ?? new Rectangle(0, 0, texture.Width, texture.Height);
        GlUniform4f(region, (float)(sprite.FlipX ? rect.Right : rect.Left) / texture.Width,
            (float)rect.Top / texture.Height, (float)(sprite.FlipX ? -rect.Width : rect.Width) / texture.Width,
            (float)rect.Height / texture.Height);
        GlViewport(sprite.Bounds.Left - bounds.Left, bounds.Bottom - sprite.Bounds.Bottom, sprite.Bounds.Width, sprite.Bounds.Height);
        GlDrawArrays(GlTriangleStrip, 0, 4);
    }

    public void ReleaseUnused(HashSet<SpriteTexture> used)
    {
        foreach ((SpriteTexture texture, Image image) in images)
            if (used.Contains(texture) == false)
            {
                GlDeleteTextures(1, image.Id, 0);
                images.Remove(texture);
            }
    }

    public void Dispose() => vertices.Dispose();

    [DllImport("libGLESv2.so")]
    static extern void glTexSubImage2D(int target, int level, int x, int y, int width, int height, int format, int type, byte[] pixels);

    readonly int program = GlCreateProgram();
    readonly int region;
    readonly ByteBuffer vertices = ByteBuffer.AllocateDirect(8)!;
    readonly Dictionary<SpriteTexture, Image> images = [];

    static int Compile(int kind, string source)
    {
        int shader = GlCreateShader(kind);
        GlShaderSource(shader, source);
        GlCompileShader(shader);
        int[] compiled = new int[1];
        GlGetShaderiv(shader, GlCompileStatus, compiled, 0);
        if (compiled[0] == 0) throw new InvalidOperationException(GlGetShaderInfoLog(shader));
        return shader;
    }

    sealed class Image(int[] id)
    {
        public int[] Id => id;
        public int Version { get; set; } = -1;
    }
}
#endif
