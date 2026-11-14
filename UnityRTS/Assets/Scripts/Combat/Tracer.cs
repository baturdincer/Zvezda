using UnityEngine;

namespace Zvezda
{
    /// <summary>Short-lived line that shows a shot. Purely cosmetic and local.</summary>
    public class Tracer : MonoBehaviour
    {
        static Material material;
        float life = 0.09f;

        public static void Spawn(Vector3 from, Vector3 to, float width)
        {
            var go = new GameObject("Tracer");
            var line = go.AddComponent<LineRenderer>();
            if (material == null) material = new Material(Shader.Find("Sprites/Default"));
            line.material = material;
            line.startColor = new Color(1f, 0.9f, 0.4f, 1f);
            line.endColor = new Color(1f, 0.5f, 0.1f, 0.6f);
            line.startWidth = line.endWidth = width;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            go.AddComponent<Tracer>();
        }

        void Update()
        {
            life -= Time.deltaTime;
            if (life <= 0f) Destroy(gameObject);
        }
    }
}
