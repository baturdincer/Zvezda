using UnityEngine;

namespace Zvezda
{
    /// <summary>Top-down RTS camera: WASD / arrow keys / screen edges to pan, mouse wheel to zoom.</summary>
    public class RtsCamera : MonoBehaviour
    {
        public static RtsCamera Instance { get; private set; }

        Vector3 focus;
        float distance = 34f;
        const float Pitch = 58f;
        bool centred;

        void Awake() { Instance = this; }

        public void Focus(Vector3 point) { focus = new Vector3(point.x, 0f, point.z); }

        void LateUpdate()
        {
            // Jump to the player's base once it exists.
            if (!centred && PlayerAgent.Local != null)
            {
                foreach (var b in World.Buildings)
                    if (b.IsSpawned && b.IsMine && b.Def.id == "assembly") { Focus(b.transform.position); centred = true; break; }
            }
            if (PlayerAgent.Local == null) centred = false;

            if (!UiState.TextFocused)
            {
                Vector3 move = Vector3.zero;
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.z += 1f;
                if (Input.GetKey(KeyCode.S) && !Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.DownArrow)) move.z -= 1f;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x += 1f;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x -= 1f;
                if (Application.isFocused && !UiState.MouseOverUi)
                {
                    Vector3 m = Input.mousePosition;
                    if (m.x >= 0 && m.y >= 0 && m.x <= Screen.width && m.y <= Screen.height)
                    {
                        if (m.x < 6) move.x -= 1f; else if (m.x > Screen.width - 6) move.x += 1f;
                        if (m.y < 6) move.z -= 1f; else if (m.y > Screen.height - 6) move.z += 1f;
                    }
                    distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * 3f, 14f, 70f);
                }
                focus += move.normalized * (distance * 0.9f * Time.unscaledDeltaTime);
            }
            float lim = GameDatabase.HalfMap;
            focus.x = Mathf.Clamp(focus.x, -lim, lim);
            focus.z = Mathf.Clamp(focus.z, -lim, lim);

            Quaternion rot = Quaternion.Euler(Pitch, 0f, 0f);
            transform.rotation = rot;
            transform.position = focus - rot * Vector3.forward * distance;
        }

        /// <summary>World position on the ground under a screen point.</summary>
        public static bool GroundPoint(Vector3 screen, out Vector3 point)
        {
            point = Vector3.zero;
            var cam = Camera.main;
            if (cam == null) return false;
            Ray ray = cam.ScreenPointToRay(screen);
            if (Mathf.Abs(ray.direction.y) < 0.0001f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0f) return false;
            point = ray.origin + ray.direction * t;
            return true;
        }
    }

    /// <summary>Shared UI flags so that game hotkeys and clicks do not fire while the UI is in use.</summary>
    public static class UiState
    {
        public static bool TextFocused;
        public static bool MouseOverUi;
        static readonly System.Collections.Generic.List<Rect> blocks = new System.Collections.Generic.List<Rect>();

        public static void BeginFrame() { blocks.Clear(); }
        public static void Block(Rect guiRect) { blocks.Add(guiRect); }

        public static void Refresh()
        {
            Vector2 m = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            MouseOverUi = false;
            foreach (var r in blocks) if (r.Contains(m)) { MouseOverUi = true; break; }
        }
    }
}
