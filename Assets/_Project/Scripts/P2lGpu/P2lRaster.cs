using System;
using AICompanion.P2lRuntime;

namespace AICompanion.P2lGpu
{
    /// <summary>
    /// Software draw of a <see cref="P2lFrame"/> using the same rules as p2l_render:
    /// pixel centers, the top-left edge rule, masks, isolated groups, and every blend mode.
    /// Pages must already hold straight RGBA in <see cref="P2lPageView.Rgba"/>.
    /// </summary>
    public static class P2lRaster
    {
        public static void Render(P2lFrame frame, int width, int height, byte[] rgba, bool straight)
        {
            var scale = Math.Min(width / frame.CanvasWidth, height / frame.CanvasHeight);
            Render(frame, scale, 0f, 0f, scale, 0f, 0f, width, height, rgba, straight);
        }

        public static void Render(P2lFrame frame, float a, float b, float c, float d, float tx, float ty,
            int width, int height, byte[] rgba, bool straight)
        {
            var pixels = new float[width * height * 4];
            var target = new Target(width, height, pixels);
            var masks = new MaskCache();
            var layers = new Target[P2lGpuSchedule.MaxGroupDepth + 1];
            var partStack = new int[layers.Length];
            var depth = 0;
            var skipped = 0;
            for (var i = 0; i < frame.CommandCount; i++)
            {
                var command = frame.Commands[i];
                if (command <= -2)
                {
                    if (depth + 1 < layers.Length)
                    {
                        depth++;
                        partStack[depth] = -2 - command;
                        layers[depth] = new Target(width, height, new float[pixels.Length]);
                    }
                    else
                    {
                        // Deeper than the layer stack: draw into the current layer. The matching
                        // end must not close that layer, or the parent group ends early.
                        skipped++;
                    }
                    continue;
                }
                if (command == -1)
                {
                    if (skipped > 0)
                    {
                        skipped--;
                        continue;
                    }
                    if (depth <= 0)
                        continue;
                    DrawLayer(frame, partStack[depth], layers[depth], depth == 1 ? target : layers[depth - 1], a, b, c, d, tx, ty, masks);
                    depth--;
                    continue;
                }
                if (command < 0 || command >= frame.MeshCount)
                    continue;
                var mesh = frame.Meshes[command];
                if (mesh.Opacity <= 0f)
                    continue;
                var destination = depth == 0 ? target : layers[depth];
                float[] coverage = null;
                if (mesh.MaskCount > 0)
                    coverage = masks.Coverage(frame, mesh.Masks, mesh.MaskCount, a, b, c, d, tx, ty, width, height);
                DrawMesh(frame, command, mesh, a, b, c, d, tx, ty, destination, mesh.Opacity, coverage, mesh.InvertMask);
            }
            P2lBlend.ToRgba8(pixels, straight, rgba);
        }

        static void DrawMesh(P2lFrame frame, int index, P2lMeshView mesh, float a, float b, float c, float d, float tx, float ty,
            Target destination, float opacity, float[] coverage, bool invert)
        {
            var texture = Texture(frame, mesh.Page);
            if (texture == null)
                return;
            Triangles(frame, index, mesh, a, b, c, d, tx, ty, destination.Width, destination.Height, mesh.Culling, (pixel, u, v) =>
            {
                Sample(texture, u, v, out var sr, out var sg, out var sb, out var sa);
                if (sa <= 0f)
                    return;
                var cr = sr * mesh.MultiplyR;
                var cg = sg * mesh.MultiplyG;
                var cb = sb * mesh.MultiplyB;
                cr += mesh.ScreenR * sa - cr * mesh.ScreenR;
                cg += mesh.ScreenG * sa - cg * mesh.ScreenG;
                cb += mesh.ScreenB * sa - cb * mesh.ScreenB;
                var k = opacity;
                if (coverage != null)
                    k *= invert ? 1f - coverage[pixel] : coverage[pixel];
                if (k <= 0f)
                    return;
                P2lBlend.Composite(mesh.ColorBlend, mesh.AlphaBlend, destination.Pixels, pixel * 4, cr * k, cg * k, cb * k, sa * k);
            });
        }

        static void DrawLayer(P2lFrame frame, int part, Target layer, Target destination, float a, float b, float c, float d, float tx, float ty, MaskCache masks)
        {
            if (part < 0 || part >= frame.PartCount)
                return;
            var group = frame.Groups[part];
            if (group.Opacity <= 0f)
                return;
            float[] coverage = null;
            if (group.MaskCount > 0)
                coverage = masks.Coverage(frame, group.Masks, group.MaskCount, a, b, c, d, tx, ty, destination.Width, destination.Height);
            var count = layer.Width * layer.Height;
            for (var pixel = 0; pixel < count; pixel++)
            {
                var at = pixel * 4;
                var la = layer.Pixels[at + 3];
                if (la <= 0f)
                    continue;
                var k = group.Opacity;
                if (coverage != null)
                    k *= group.InvertMask ? 1f - coverage[pixel] : coverage[pixel];
                var alpha = la * k;
                if (alpha <= 0f)
                    continue;
                var cr = Clamp01(layer.Pixels[at] / la) * group.MultiplyR;
                var cg = Clamp01(layer.Pixels[at + 1] / la) * group.MultiplyG;
                var cb = Clamp01(layer.Pixels[at + 2] / la) * group.MultiplyB;
                cr += group.ScreenR - cr * group.ScreenR;
                cg += group.ScreenG - cg * group.ScreenG;
                cb += group.ScreenB - cb * group.ScreenB;
                P2lBlend.Composite(group.ColorBlend, group.AlphaBlend, destination.Pixels, at, cr * alpha, cg * alpha, cb * alpha, alpha);
            }
        }

        static void Triangles(P2lFrame frame, int index, P2lMeshView mesh, float a, float b, float c, float d, float tx, float ty,
            int width, int height, bool cull, Action<int, float, float> fragment)
        {
            var mirrored = a * d - b * c < 0f;
            var vertices = mesh.Vertices;
            var uvs = mesh.Uvs;
            var indices = mesh.Indices;
            for (var t = 0; t + 2 < mesh.IndexCount; t += 3)
            {
                var ia = indices[t];
                var ib = indices[t + 1];
                var ic = indices[t + 2];
                if (ia * 2 + 1 >= vertices.Length || ib * 2 + 1 >= vertices.Length || ic * 2 + 1 >= vertices.Length)
                    continue;
                Apply(a, b, tx, c, d, ty, vertices[ia * 2], vertices[ia * 2 + 1], out var ax, out var ay);
                Apply(a, b, tx, c, d, ty, vertices[ib * 2], vertices[ib * 2 + 1], out var bx, out var by);
                Apply(a, b, tx, c, d, ty, vertices[ic * 2], vertices[ic * 2 + 1], out var cx, out var cy);
                var area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                if (Math.Abs(area) < 1e-12f || float.IsNaN(area) || float.IsInfinity(area) || (cull && (area > 0f) != mirrored))
                    continue;
                var x0 = (long)Math.Max(0, Math.Floor(Math.Min(ax, Math.Min(bx, cx)) - 0.5f));
                var x1 = (long)Math.Min(width - 1, Math.Ceiling(Math.Max(ax, Math.Max(bx, cx)) - 0.5f));
                var y0 = (long)Math.Max(0, Math.Floor(Math.Min(ay, Math.Min(by, cy)) - 0.5f));
                var y1 = (long)Math.Min(height - 1, Math.Ceiling(Math.Max(ay, Math.Max(by, cy)) - 0.5f));
                if (x0 > x1 || y0 > y1)
                    continue;
                var inv = 1f / area;
                for (var y = y0; y <= y1; y++)
                {
                    var py = y + 0.5f;
                    for (var x = x0; x <= x1; x++)
                    {
                        var px = x + 0.5f;
                        var w0 = ((bx - px) * (cy - py) - (by - py) * (cx - px)) * inv;
                        var w1 = ((cx - px) * (ay - py) - (cy - py) * (ax - px)) * inv;
                        var w2 = 1f - w0 - w1;
                        if (!Inside(w0, by - cy, cx - bx) || !Inside(w1, cy - ay, ax - cx) || !Inside(w2, ay - by, bx - ax))
                            continue;
                        var u = w0 * uvs[ia * 2] + w1 * uvs[ib * 2] + w2 * uvs[ic * 2];
                        var v = w0 * uvs[ia * 2 + 1] + w1 * uvs[ib * 2 + 1] + w2 * uvs[ic * 2 + 1];
                        fragment((int)(y * width + x), u, v);
                    }
                }
            }
        }

        static bool Inside(float w, float dy, float dx)
        {
            return w > 0f || (w == 0f && (dy > 0f || (dy == 0f && dx < 0f)));
        }

        static void Apply(float a, float b, float tx, float c, float d, float ty, float x, float y, out float ox, out float oy)
        {
            ox = a * x + b * y + tx;
            oy = c * x + d * y + ty;
        }

        static P2lPageView Texture(P2lFrame frame, int page)
        {
            if (page < 0 || page >= frame.PageCount)
                return null;
            var texture = frame.Pages[page];
            if (texture.Rgba == null || texture.Width <= 0 || texture.Height <= 0)
                return null;
            return texture;
        }

        static void Sample(P2lPageView texture, float u, float v, out float r, out float g, out float b, out float a)
        {
            var w = texture.Width;
            var h = texture.Height;
            var fx = Clamp(u * w - 0.5f, 0f, w - 1);
            var fy = Clamp(v * h - 0.5f, 0f, h - 1);
            var x0 = (int)fx;
            var y0 = (int)fy;
            var x1 = Math.Min(x0 + 1, w - 1);
            var y1 = Math.Min(y0 + 1, h - 1);
            var tx = fx - x0;
            var ty = fy - y0;
            Texel(texture, x0, y0, out var ar, out var ag, out var ab, out var aa);
            Texel(texture, x1, y0, out var br, out var bg, out var bb, out var ba);
            Texel(texture, x0, y1, out var cr, out var cg, out var cb, out var ca);
            Texel(texture, x1, y1, out var dr, out var dg, out var db, out var da);
            r = Lerp(Lerp(ar, br, tx), Lerp(cr, dr, tx), ty);
            g = Lerp(Lerp(ag, bg, tx), Lerp(cg, dg, tx), ty);
            b = Lerp(Lerp(ab, bb, tx), Lerp(cb, db, tx), ty);
            a = Lerp(Lerp(aa, ba, tx), Lerp(ca, da, tx), ty);
        }

        static void Texel(P2lPageView texture, int x, int y, out float r, out float g, out float b, out float a)
        {
            var i = (y * texture.Width + x) * 4;
            a = texture.Rgba[i + 3] / 255f;
            r = texture.Rgba[i] / 255f * a;
            g = texture.Rgba[i + 1] / 255f * a;
            b = texture.Rgba[i + 2] / 255f * a;
        }

        static float Lerp(float p, float q, float t)
        {
            return p + (q - p) * t;
        }

        static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        static float Clamp01(float value)
        {
            return Clamp(value, 0f, 1f);
        }

        sealed class Target
        {
            public readonly int Width;
            public readonly int Height;
            public readonly float[] Pixels;
            public Target(int width, int height, float[] pixels)
            {
                Width = width;
                Height = height;
                Pixels = pixels;
            }
        }

        sealed class MaskCache
        {
            readonly int[][] _keys = new int[8][];
            readonly float[][] _values = new float[8][];
            int _count;

            public float[] Coverage(P2lFrame frame, int[] ids, int count, float a, float b, float c, float d, float tx, float ty, int width, int height)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (Same(_keys[i], ids, count))
                        return _values[i];
                }
                var coverage = new float[width * height];
                for (var m = 0; m < count; m++)
                {
                    var id = ids[m];
                    if (id < 0 || id >= frame.MeshCount)
                        continue;
                    var mesh = frame.Meshes[id];
                    var texture = Texture(frame, mesh.Page);
                    if (texture == null)
                        continue;
                    Triangles(frame, id, mesh, a, b, c, d, tx, ty, width, height, mesh.Culling, (pixel, u, v) =>
                    {
                        Sample(texture, u, v, out _, out _, out _, out var alpha);
                        coverage[pixel] += alpha * (1f - coverage[pixel]);
                    });
                }
                if (_count < _keys.Length)
                {
                    var key = new int[count];
                    Array.Copy(ids, key, count);
                    _keys[_count] = key;
                    _values[_count] = coverage;
                    _count++;
                }
                return coverage;
            }

            static bool Same(int[] key, int[] ids, int count)
            {
                if (key == null || key.Length != count)
                    return false;
                for (var i = 0; i < count; i++)
                {
                    if (key[i] != ids[i])
                        return false;
                }
                return true;
            }
        }
    }
}
