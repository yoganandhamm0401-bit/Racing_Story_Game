using UnityEngine;

namespace RacingStory.Cars
{
    // One shared, dynamically updated mesh of skid-mark quads (ring buffer), so any number
    // of wheels cost a single draw call. Wheels call AddSkid every frame they are sliding;
    // passing -1 as the last index starts a new, unconnected strip.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SkidMarks : MonoBehaviour
    {
        public int maxMarks = 1500;
        public float markWidth = 0.26f;
        public float groundOffset = 0.02f;
        public float minDistance = 0.12f;

        struct Mark { public Vector3 pos, normal, right; public float intensity; public int last; }

        Mark[] marks;
        int index;
        bool dirty;
        Mesh mesh;
        Vector3[] verts;
        Vector3[] normals;
        Color[] colors;
        Vector2[] uvs;
        int[] tris;

        void Awake()
        {
            marks = new Mark[maxMarks];
            verts = new Vector3[maxMarks * 4];
            normals = new Vector3[maxMarks * 4];
            colors = new Color[maxMarks * 4];
            uvs = new Vector2[maxMarks * 4];
            tris = new int[maxMarks * 6];
            for (int i = 0; i < maxMarks; i++)
            {
                tris[i * 6 + 0] = i * 4 + 0; tris[i * 6 + 1] = i * 4 + 2; tris[i * 6 + 2] = i * 4 + 1;
                tris[i * 6 + 3] = i * 4 + 2; tris[i * 6 + 4] = i * 4 + 3; tris[i * 6 + 5] = i * 4 + 1;
            }
            mesh = new Mesh { name = "SkidMarks" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.triangles = tris;
            GetComponent<MeshFilter>().sharedMesh = mesh;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
        }

        /// Returns the new mark index (pass it back next frame to continue the strip).
        public int AddSkid(Vector3 pos, Vector3 normal, float intensity, int lastIndex)
        {
            intensity = Mathf.Clamp01(intensity);
            if (lastIndex >= 0 && (pos - marks[lastIndex].pos).sqrMagnitude < minDistance * minDistance)
                return lastIndex;
            var m = new Mark { pos = pos + normal * groundOffset, normal = normal, intensity = intensity, last = lastIndex };
            Vector3 dir = lastIndex >= 0 ? pos - marks[lastIndex].pos : Vector3.forward;
            m.right = Vector3.Cross(dir, normal).normalized;
            marks[index] = m;
            if (lastIndex >= 0) Build(index, marks[lastIndex], m);
            else
            {
                // strip start: collapse whatever old quad lived in this ring slot
                int v = index * 4;
                verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = m.pos;
            }
            int used = index;
            index = (index + 1) % maxMarks;
            dirty = true;
            return used;
        }

        void Build(int i, Mark a, Mark b)
        {
            float half = markWidth * 0.5f;
            Vector3 ra = (a.last >= 0 ? a.right : b.right) * half;
            Vector3 rb = b.right * half;
            int v = i * 4;
            verts[v + 0] = a.pos - ra; verts[v + 1] = a.pos + ra;
            verts[v + 2] = b.pos - rb; verts[v + 3] = b.pos + rb;
            normals[v] = normals[v + 1] = a.normal;
            normals[v + 2] = normals[v + 3] = b.normal;
            colors[v] = colors[v + 1] = new Color(0, 0, 0, a.intensity);
            colors[v + 2] = colors[v + 3] = new Color(0, 0, 0, b.intensity);
            uvs[v] = new Vector2(0, 0); uvs[v + 1] = new Vector2(1, 0);
            uvs[v + 2] = new Vector2(0, 1); uvs[v + 3] = new Vector2(1, 1);
        }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.RecalculateBounds();
            // bounds of a ring buffer can span the whole track; keep it from being culled
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
        }
    }
}
