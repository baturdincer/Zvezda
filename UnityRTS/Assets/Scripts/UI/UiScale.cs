using System.Collections.Generic;
using UnityEngine;

namespace Zvezda
{
    /// <summary>
    /// Resolution independence for the IMGUI interface.
    ///
    /// Every panel is laid out in "GUI units" on a logical screen (W x H) that is the real screen divided
    /// by <see cref="Scale"/>; <see cref="Begin"/> installs the matching GUI.matrix. At 1280x720 the logical
    /// screen is 1280x720, at 1920x1080 it is still 1280x720 (scale 1.5), at 1024x600 it is 1280x750
    /// (scale 0.8, the lower limit). Code must therefore use UiScale.W / H, never Screen.width / height,
    /// for anything drawn, and convert pixel positions (mouse, WorldToScreenPoint) with PixelToGui.
    /// </summary>
    public static class UiScale
    {
        /// <summary>The F9 stress test previews other resolutions by pretending the screen has this size (0 = real).</summary>
        public static int VirtualW, VirtualH;

        /// <summary>Reference scale (0.8 .. 2.5) of the current (virtual) resolution.</summary>
        public static float Factor { get; private set; } = 1f;
        /// <summary>Real pixels per GUI unit.</summary>
        public static float Scale { get; private set; } = 1f;
        /// <summary>Logical screen size in GUI units.</summary>
        public static float W { get; private set; } = UiMath.RefW;
        public static float H { get; private set; } = UiMath.RefH;

        public static void Refresh()
        {
            float sw = Screen.width, sh = Screen.height;
            bool virt = VirtualW > 0 && VirtualH > 0;
            float vw = virt ? VirtualW : sw, vh = virt ? VirtualH : sh;
            Factor = UiMath.Factor(vw, vh);
            Scale = UiMath.PixelsPerUnit(Factor, UiMath.FitToReal(sw, sh, virt ? VirtualW : 0f, virt ? VirtualH : 0f));
            W = vw / Factor;
            H = vh / Factor;
        }

        public readonly struct Scope : System.IDisposable
        {
            readonly Matrix4x4 saved;
            public Scope(Matrix4x4 saved) { this.saved = saved; }
            public void Dispose() { GUI.matrix = saved; }
        }

        /// <summary>Use inside OnGUI: <c>using (UiScale.Begin()) { ... }</c>.</summary>
        public static Scope Begin()
        {
            Refresh();
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            return new Scope(saved);
        }

        /// <summary>A point with a bottom-left origin in real pixels (Input.mousePosition, WorldToScreenPoint) to GUI space.</summary>
        public static Vector2 PixelToGui(Vector2 pixel)
        {
            UiMath.PixelToGui(pixel.x, pixel.y, Screen.height, Scale, out float gx, out float gy);
            return new Vector2(gx, gy);
        }

        public static Vector2 PixelToGui(Vector3 pixel) => PixelToGui(new Vector2(pixel.x, pixel.y));

        /// <summary>A rectangle given as MinMax in bottom-left-origin pixels (the selection box) to GUI space.</summary>
        public static Rect PixelRectToGui(Rect pixelRect)
        {
            var topLeft = PixelToGui(new Vector2(pixelRect.xMin, pixelRect.yMax));
            var bottomRight = PixelToGui(new Vector2(pixelRect.xMax, pixelRect.yMin));
            return Rect.MinMaxRect(topLeft.x, topLeft.y, bottomRight.x, bottomRight.y);
        }
    }

    /// <summary>Shared layout numbers that several independent OnGUI owners need to agree on.</summary>
    public static class UiLayout
    {
        public const float Margin = 8f;
        /// <summary>Height of the top bar as drawn last frame (it grows when resource chips need a second row).</summary>
        public static float TopBarH = 34f;
    }

    /// <summary>Shared UI flags so that game hotkeys and clicks do not fire while the UI is in use.</summary>
    public static class UiState
    {
        public static bool TextFocused;
        public static bool MouseOverUi;

        static readonly List<Rect> blocks = new List<Rect>();
        static int blockFrame = -1;

        /// <summary>
        /// Registers a rectangle (GUI units) that swallows mouse input. Called from OnGUI by every panel,
        /// on both Layout and Repaint events; the list is rebuilt once per frame, so a panel that is no
        /// longer drawn stops blocking one frame later regardless of the order the OnGUI callers run in.
        /// </summary>
        public static void Block(Rect guiRect)
        {
            if (blockFrame != Time.frameCount) { blocks.Clear(); blockFrame = Time.frameCount; }
            blocks.Add(guiRect);
        }

        /// <summary>Call from Update: compares the mouse, converted to GUI units, with last frame's panels.</summary>
        public static void Refresh()
        {
            UiScale.Refresh();
            MouseOverUi = false;
            if (Time.frameCount - blockFrame > 1) return;
            Vector2 m = UiScale.PixelToGui(new Vector2(Input.mousePosition.x, Input.mousePosition.y));
            foreach (var r in blocks) if (r.Contains(m)) { MouseOverUi = true; break; }
        }
    }
}
