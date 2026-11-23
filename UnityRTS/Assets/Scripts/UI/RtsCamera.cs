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
        /// <summary>The farthest the camera may rise: more on a bigger map (96 -> 70, 192 -> 110) so a wider part of it can be overviewed.</summary>
        static float MaxDistance => Mathf.Clamp(GameDatabase.Map.mapSize * 0.58f, 70f, 130f);
        bool centred;

        void Awake() { Instance = this; }

        public void Focus(Vector3 point) { focus = new Vector3(point.x, 0f, point.z); }

        void LateUpdate()
        {
            // Jump to the player's base once it exists.
            if (!centred && PlayerAgent.Local != null)
            {
                foreach (var b in World.Buildings)
                    if (b.IsSpawned && b.IsMine && b.Def.IsHeadquarters && !b.Def.buildable) { Focus(b.transform.position); centred = true; break; }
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
                    distance = Mathf.Clamp(distance - Input.mouseScrollDelta.y * 3f, 14f, MaxDistance);
                }
                focus += move.normalized * (distance * 0.9f * Time.unscaledDeltaTime);
            }
            float lim = GameDatabase.HalfMap - 2f;                 // the camera stays over the map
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
}
