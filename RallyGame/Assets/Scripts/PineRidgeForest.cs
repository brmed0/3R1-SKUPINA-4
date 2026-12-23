using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// One forest per stage. The planting file is sorted into 36 m cells.
// Each record stores a local position, rotation, width, height and species.
[ExecuteAlways, DisallowMultipleComponent]
public sealed class PineRidgeForest : MonoBehaviour
{
    [System.Serializable]
    public struct Species
    {
        public Mesh closeMesh, distantMesh;
        public Material bark, foliage, silhouette;
        public float range;
    }

    [SerializeField] private TextAsset planting;
    [SerializeField] private Species[] species;
    [SerializeField, Range(120, 550)] private float viewDistance = 520;
    [SerializeField, Range(25, 150)] private float detailDistance = 100;

    struct Cell { public Bounds bounds; public int start, end; }
    struct Plant { public Matrix4x4 matrix; public Vector3 position; public int type; public float detail, radius; }
    Cell[] cells;
    Plant[] plants;
    Batch[] close, distant;
    Matrix4x4 placement;
    readonly Plane[] planes = new Plane[6];

    // Small fixed buffers also fit targets with 64 KB constant buffers.
    sealed class Batch
    {
        readonly Matrix4x4[] matrices = new Matrix4x4[256];
        static readonly int FadeId = Shader.PropertyToID("_ForestFade");
        readonly float[] coverage = new float[256];
        readonly MaterialPropertyBlock properties;
        readonly Mesh mesh;
        readonly Material first, second;
        readonly bool shadows;
        int count;
        public Batch(Mesh mesh, Material first, Material second)
        {
            this.mesh = mesh;
            this.first = first;
            this.second = second;
            shadows = second != null;
            if (first.HasProperty(FadeId)) properties = new MaterialPropertyBlock();
        }
        public void Add(Camera camera, in Matrix4x4 matrix, float fade = 1f)
        {
            coverage[count] = fade;
            matrices[count++] = matrix;
            if (count == matrices.Length) Flush(camera);
        }
        public void Flush(Camera camera)
        {
            if (count == 0) return;
            properties?.SetFloatArray(FadeId, coverage);
            var rp = new RenderParams(first)
            {
                camera = camera, receiveShadows = true, matProps = properties,
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off,
                motionVectorMode = MotionVectorGenerationMode.Camera
            };
            Graphics.RenderMeshInstanced(rp, mesh, 0, matrices, count);
            if (second)
            {
                rp.material = second;
                Graphics.RenderMeshInstanced(rp, mesh, 1, matrices, count);
            }
            count = 0;
        }
    }

    void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Draw;
        cells = null;
        plants = null;
    }
    void OnValidate() => cells = null;

    void Prepare()
    {
        placement = transform.localToWorldMatrix;
        close = new Batch[species.Length];
        distant = new Batch[species.Length];
        for (int i = 0; i < species.Length; ++i)
        {
            Species tree = species[i];
            close[i] = new Batch(tree.closeMesh, tree.bark, tree.foliage);
            distant[i] = new Batch(tree.distantMesh, tree.silhouette, null);
        }

        using var reader = new BinaryReader(new MemoryStream(planting.bytes));
        plants = new Plant[reader.ReadInt32()];
        var blocks = new List<Cell>();
        for (int index = 0; index < plants.Length;)
        {
            var cell = new Cell { start = index, end = index + reader.ReadInt32() };
            for (; index < cell.end; index++)
            {
                var point = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                Quaternion rotation = Quaternion.Euler(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                float width = reader.ReadSingle(), height = reader.ReadSingle();
                int type = reader.ReadByte();
                Vector3 p = placement.MultiplyPoint3x4(point);
                float factor = species[type].closeMesh == species[type].distantMesh
                    ? 0f : Mathf.Clamp(height, .72f, 1.18f) * detailDistance;
                plants[index] = new Plant
                {
                    type = type, position = p, detail = factor, radius = height * 6.5f,
                    matrix = placement * Matrix4x4.TRS(point, rotation, new Vector3(width, height, width))
                };
                if (index == cell.start) cell.bounds = new Bounds(p, Vector3.zero);
                else cell.bounds.Encapsulate(p);
            }
            cell.bounds.Expand(new Vector3(24, 44, 24));
            blocks.Add(cell);
        }
        cells = blocks.ToArray();
    }

    void Draw(ScriptableRenderContext context, Camera camera)
    {
        if (!planting || species == null || species.Length == 0 ||
            camera.cameraType == CameraType.Preview || (camera.cullingMask & (1 << gameObject.layer)) == 0) return;
        if (cells == null || placement != transform.localToWorldMatrix) Prepare();

        Vector3 eye = camera.transform.position;
        float range = Mathf.Min(viewDistance * RallyGraphics.ForestRangeScale, camera.farClipPlane);
        float maxSq = range * range;
        GeometryUtility.CalculateFrustumPlanes(camera, planes);
        foreach (var cell in cells)
        {
            float distance = cell.bounds.SqrDistance(eye);
            // Retain nearby trees behind the camera for shadows crossing the lane.
            if (distance > maxSq || (distance > 625 && !GeometryUtility.TestPlanesAABB(planes, cell.bounds))) continue;
            for (int i = cell.start; i < cell.end; ++i)
            {
                ref readonly Plant p = ref plants[i];
                float sq = (p.position - eye).sqrMagnitude;
                float limit = species[p.type].range;
                if (sq > maxSq || sq > limit * limit) continue;
                // The GPU culls instanced batches as a whole. Reject off-screen
                // trees before grouping, except for nearby shadow casters.
                if (sq > 625f)
                {
                    Vector3 middle = p.position + Vector3.up * (.78f * p.radius);
                    if (planes[0].GetDistanceToPoint(middle) < -p.radius ||
                        planes[1].GetDistanceToPoint(middle) < -p.radius ||
                        planes[2].GetDistanceToPoint(middle) < -p.radius ||
                        planes[3].GetDistanceToPoint(middle) < -p.radius) continue;
                }
                // Grass uses the same mesh at every distance.
                if (p.detail == 0f)
                {
                    // Stable thinning keeps the same grass clumps as the car moves.
                    if ((i & 3) >= RallyGraphics.GrassDensity) continue;
                    distant[p.type].Add(camera, p.matrix);
                    continue;
                }

                float meters = Mathf.Sqrt(sq);
                float end = Mathf.Min(limit, range);
                float visibility = Mathf.SmoothStep(0f, 1f, (end - meters) / (end * .24f));
                float detail = Mathf.Min(p.detail * RallyGraphics.TreeDetailScale, end * .6f);
                float blend = Mathf.SmoothStep(0f, 1f, (detail * 1.25f - meters) / (detail * .5f));
                if (blend > 0f) close[p.type].Add(camera, p.matrix, blend);
                // Negative coverage draws exactly the pixels omitted by the close mesh.
                if (blend < 1f) distant[p.type].Add(camera, p.matrix, blend > 0f ? -blend : visibility);
            }
        }
        for (int i = 0; i < species.Length; ++i)
        {
            close[i].Flush(camera);
            distant[i].Flush(camera);
        }
    }
}
