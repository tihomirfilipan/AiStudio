using AgOpenGPS.Core;
using OpenTK.Graphics.OpenGL;
using System;
using System.Text;

namespace AgOpenGPS.Core.DrawLib
{
    public class Font
    {
        private readonly Camera _camera;
        private readonly Texture2D _fontTexture;

        public const int GlyphsPerLine = 16;
        public const int GlyphWidth = 16;
        public const int GlyphHeight = 32;
        public const int CharXSpacing = 16;

        public const int textureWidth = 256;

        public const int textureHeight = 256;

        public Font(Camera camera, Texture2D fontTexture)
        {
            _camera = camera;
            _fontTexture = fontTexture;
        }

        // size: multiplier on the camera-distance based text size (1.0 = default).
        // center: text centred on (x1, y1) instead of starting there.
        public void DrawText3D(
            double x1, double y1, string text, double camHeadingHint, double size = 1.0, bool center = false)
        {
            double x = 0, y = 0;
            double scale = size;

            GL.PushMatrix();

            GL.Translate(x1, y1, 0);

            if (_camera.PitchInDegrees < -45)
            {
                GL.Rotate(90, 1, 0, 0);
                if (_camera.FollowDirectionHint) GL.Rotate(-camHeadingHint, 0, 1, 0);
                size = -_camera.camSetDistance;
                size = Math.Pow(size, 0.8);
                size /= 800;
                size *= scale;
            }
            else
            {
                if (_camera.FollowDirectionHint) GL.Rotate(-camHeadingHint, 0, 0, 1);
                size = -_camera.camSetDistance;
                size = Math.Pow(size, 0.85);
                size /= 1000;
                size *= scale;
            }
            if (center)
            {
                x -= text.Length * CharXSpacing * size * 0.5;
                y -= GlyphHeight * size * 0.5;
            }
            double yTop = y + GlyphHeight * size;
            double yBottom = y;
            DrawText(x, yBottom, yTop, text, size);

            GL.PopMatrix();
        }

        public void DrawText(double x, double y, string text, double size = 1.0)
        {
            double yBottom = y + GlyphHeight * size;
            double yTop = y;
            DrawText(x, yBottom, yTop, text, size);
        }

        // The texture has 128 cells: ASCII from 32 on, the letters below are in the first row
        private const string ExtraLetters = "\u010D\u0107\u0111\u0161\u017E\u010C\u0106\u0110\u0160\u017D\u00E4\u00F6\u00FC\u00C4\u00D6\u00DC";

        private static int GlyphIndex(char c)
        {
            if (c < ' ') return ' ';
            if (c < 128) return c;
            if (char.IsSurrogate(c)) return '?';
            int i = ExtraLetters.IndexOf(c);
            if (i >= 0) return i;
            // any other letter without its accent
            char plain = c.ToString().Normalize(NormalizationForm.FormD)[0];
            return plain < 128 ? plain : '?';
        }

        private void DrawText(double x, double yBottom, double yTop, string text, double size)
        {
            _fontTexture.Bind();
            GL.Enable(EnableCap.Texture2D);
            GL.Begin(PrimitiveType.Quads);

            double u_step = GlyphWidth / (double)textureWidth;
            double v_step = GlyphHeight / (double)textureHeight;

            for (int n = 0; n < text.Length; n++)
            {
                int idx = GlyphIndex(text[n]);
                double u = idx % GlyphsPerLine * u_step;
                double v = idx / GlyphsPerLine * v_step;

                GL.TexCoord2(u, v);
                GL.Vertex2(x, yTop);
                GL.TexCoord2(u + u_step, v);
                GL.Vertex2(x + GlyphWidth * size, yTop);
                GL.TexCoord2(u + u_step, v + v_step);
                GL.Vertex2(x + GlyphWidth * size, yBottom);
                GL.TexCoord2(u, v + v_step);
                GL.Vertex2(x, yBottom);

                x += CharXSpacing * size;
            }
            GL.End();
            GL.Disable(EnableCap.Texture2D);
        }
    }
}