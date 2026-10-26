using helengine;

namespace DemoDisc.Raytracing {
    /// <summary>
    /// Loads owned CPU-readable model assets for software trace-scene construction.
    /// </summary>
    public interface ISoftwareModelAssetSource {
        /// <summary>
        /// Loads one owned raw model for a stable scene reference.
        /// </summary>
        /// <param name="reference">Stable scene asset reference.</param>
        /// <returns>An owned raw model asset that the caller must dispose.</returns>
        [NativeOwnedReturn]
        ModelAsset LoadOwned(SceneAssetReference reference);
    }

    /// <summary>
    /// Loads CPU-readable model assets through the normal content pipeline.
    /// </summary>
    public sealed class ContentSoftwareModelAssetSource : ISoftwareModelAssetSource {
        /// <summary>
        /// Content manager borrowed by this source for model loads.
        /// </summary>
        readonly ContentManager contentManager;

        /// <summary>
        /// Initializes one content-backed software model source.
        /// </summary>
        /// <param name="contentManager">Content manager used to resolve model references.</param>
        public ContentSoftwareModelAssetSource(ContentManager contentManager) {
            this.contentManager = contentManager ?? throw new ArgumentNullException(nameof(contentManager));
        }

        /// <summary>
        /// Loads an owned CPU-readable model using the reference relative path.
        /// </summary>
        /// <param name="reference">File-backed or generated scene asset reference.</param>
        /// <returns>An owned raw model asset.</returns>
        [NativeOwnedReturn]
        public ModelAsset LoadOwned(SceneAssetReference reference) {
            if (reference == null) {
                throw new ArgumentNullException(nameof(reference));
            }
            if (string.IsNullOrWhiteSpace(reference.RelativePath)) {
                throw new InvalidOperationException("Software model references must include a relative path.");
            }

            return contentManager.Load<ModelAsset>(reference.RelativePath, RuntimeContentProcessorIds.ModelAsset);
        }
    }

    /// <summary>
    /// Stores one compact triangle in the coordinate space selected by its owner.
    /// </summary>
    public readonly struct SoftwareTriangle {
        /// <summary>
        /// Stored payload including native alignment at the selected Real width; 52 bytes at binary32.
        /// </summary>
        public static int OwnedBytes {
            get {
                int scalarBytes = RealRepresentation.StorageBits / 8;
                int alignment = Math.Max(4, scalarBytes);
                return ((12 * scalarBytes + 4 + alignment - 1) / alignment) * alignment;
            }
        }

        /// <summary>
        /// Gets the first transformed triangle corner.
        /// </summary>
        public float3 P0 { get; }

        /// <summary>
        /// Gets the transformed edge from the first to the second corner.
        /// </summary>
        public float3 Edge1 { get; }

        /// <summary>
        /// Gets the transformed edge from the first to the third corner.
        /// </summary>
        public float3 Edge2 { get; }

        /// <summary>
        /// Gets the normalized geometric normal recomputed from transformed edges.
        /// </summary>
        public float3 GeometricNormal { get; }

        /// <summary>
        /// Gets the flattened material index for this triangle.
        /// </summary>
        public int MaterialIndex { get; }

        /// <summary>
        /// Gets the transformed triangle centroid.
        /// </summary>
        public float3 Centroid { get { return P0 + (Edge1 / 3f + Edge2 / 3f); } }

        /// <summary>
        /// Gets the transformed triangle minimum bounds.
        /// </summary>
        public float3 BoundsMin {
            get {
                float3 value = float3.Min(P0, float3.Min(P0 + Edge1, P0 + Edge2));
                return new float3(ExpandBound(value.X, false), ExpandBound(value.Y, false), ExpandBound(value.Z, false));
            }
        }

        /// <summary>
        /// Gets the transformed triangle maximum bounds.
        /// </summary>
        public float3 BoundsMax {
            get {
                float3 value = float3.Max(P0, float3.Max(P0 + Edge1, P0 + Edge2));
                return new float3(ExpandBound(value.X, true), ExpandBound(value.Y, true), ExpandBound(value.Z, true));
            }
        }

        /// <summary>
        /// Initializes one compact triangle.
        /// </summary>
        /// <param name="p0">First triangle corner.</param>
        /// <param name="edge1">First transformed edge.</param>
        /// <param name="edge2">Second transformed edge.</param>
        /// <param name="geometricNormal">Normalized geometric normal.</param>
        /// <param name="materialIndex">Flattened material index.</param>
        public SoftwareTriangle(float3 p0, float3 edge1, float3 edge2, float3 geometricNormal, int materialIndex) {
            P0 = p0;
            Edge1 = edge1;
            Edge2 = edge2;
            GeometricNormal = geometricNormal;
            MaterialIndex = materialIndex;
        }

        /// <summary>Encloses endpoint-addition rounding by one stored ULP without changing ray geometry.
        /// Finite extrema saturate at their format's maximum; genuinely non-finite geometry remains invalid.
        /// Only derived initialization metadata calls this helper; no persistent cache or per-ray work is added.</summary>
        /// <param name="value">Rounded finite endpoint extremum, or an invalid value left for normal validation.</param>
        /// <param name="upper">Whether the bound must move toward positive infinity.</param>
        /// <returns>The adjacent outward stored value, saturated to keep finite extrema finite.</returns>
        static Real ExpandBound(Real value, bool upper) {
            int storageBits = RealRepresentation.StorageBits;
            if (storageBits == 64) {
                double number = (double)value;
                if (!double.IsFinite(number)) return value;
                long bits = number == 0d
                    ? (upper ? 1L : long.MinValue + 1L)
                    : BitConverter.DoubleToInt64Bits(number) + ((number > 0d) == upper ? 1L : -1L);
                double expanded = BitConverter.Int64BitsToDouble(bits);
                return double.IsFinite(expanded) ? (Real)expanded : value;
            }
            float single = (float)value;
            if (!float.IsFinite(single)) return value;
            if (storageBits == 16) {
                int bits = value == 0f
                    ? (upper ? 1 : 0x8001)
                    : Binary16Codec.Encode((double)value) + ((value > 0f) == upper ? 1 : -1);
                float expanded = Binary16Codec.Decode((ushort)bits);
                return float.IsFinite(expanded) ? (Real)expanded : value;
            }
            int singleBits = single == 0f
                ? (upper ? 1 : int.MinValue + 1)
                : BitConverter.SingleToInt32Bits(single) + ((single > 0f) == upper ? 1 : -1);
            float result = BitConverter.Int32BitsToSingle(singleBits);
            return float.IsFinite(result) ? (Real)result : value;
        }
    }

    /// <summary>
    /// Stores one compact diffuse and pre-multiplied emissive material.
    /// </summary>
    public readonly struct SoftwareMaterialData {
        /// <summary>
        /// Explicit owned bytes for one compact material element.
        /// </summary>
        public const int OwnedBytes = 44;

        /// <summary>
        /// Gets the diffuse color.
        /// </summary>
        public float3 DiffuseColor { get; }

        /// <summary>
        /// Gets the emission color after strength has been applied.
        /// </summary>
        public float3 Emission { get; }

        /// <summary>
        /// Initializes one compact material.
        /// </summary>
        /// <param name="diffuseColor">Diffuse color.</param>
        /// <param name="emission">Pre-multiplied emission.</param>
        public SoftwareMaterialData(float3 diffuseColor, float3 emission)
            : this(diffuseColor, emission, SoftwareMaterialKind.Diffuse, float3.One, 1.5f) {
        }

        /// <summary>Gets the surface scattering law.</summary>
        public SoftwareMaterialKind Kind { get; }

        /// <summary>Gets the ideal mirror reflectance.</summary>
        public float3 ReflectionColor { get; }

        /// <summary>Gets the glass refractive index relative to air.</summary>
        public float IndexOfRefraction { get; }

        /// <summary>Initializes a compact material with explicit scattering parameters.</summary>
        /// <param name="diffuseColor">Diffuse albedo used by diffuse materials.</param>
        /// <param name="emission">Pre-multiplied emitter radiance.</param>
        /// <param name="kind">Scattering law.</param>
        /// <param name="reflectionColor">Mirror reflectance in the unit color cube.</param>
        /// <param name="indexOfRefraction">Glass index relative to air, at least one.</param>
        public SoftwareMaterialData(float3 diffuseColor, float3 emission, SoftwareMaterialKind kind, float3 reflectionColor, float indexOfRefraction) {
            DiffuseColor = diffuseColor;
            Emission = emission;
            Kind = kind;
            ReflectionColor = reflectionColor;
            IndexOfRefraction = indexOfRefraction;
        }
    }

    /// <summary>
    /// Stores the one rectangular area emitter derived from the authored scene.
    /// </summary>
    public readonly struct SoftwareAreaLight {
        /// <summary>
        /// Explicit owned bytes for one compact area-light element.
        /// </summary>
        public const int OwnedBytes = 72;

        /// <summary>
        /// Gets one rectangle corner.
        /// </summary>
        public float3 Corner { get; }

        /// <summary>
        /// Gets the first rectangle edge vector.
        /// </summary>
        public float3 Edge1 { get; }

        /// <summary>
        /// Gets the second rectangle edge vector.
        /// </summary>
        public float3 Edge2 { get; }

        /// <summary>
        /// Gets the rectangle normal pointing into the containing box.
        /// </summary>
        public float3 InwardNormal { get; }

        /// <summary>
        /// Gets the positive rectangle area.
        /// </summary>
        public float Area { get; }

        /// <summary>
        /// Gets the pre-multiplied rectangle emission.
        /// </summary>
        public float3 Emission { get; }

        /// <summary>
        /// Gets the first selected emitter triangle index.
        /// </summary>
        public int FirstTriangleIndex { get; }

        /// <summary>
        /// Gets the second selected emitter triangle index.
        /// </summary>
        public int SecondTriangleIndex { get; }

        /// <summary>
        /// Initializes one compact rectangle light.
        /// </summary>
        /// <param name="corner">Rectangle corner.</param>
        /// <param name="edge1">First rectangle edge.</param>
        /// <param name="edge2">Second rectangle edge.</param>
        /// <param name="inwardNormal">Inward normal.</param>
        /// <param name="area">Rectangle area.</param>
        /// <param name="emission">Pre-multiplied emission.</param>
        /// <param name="firstTriangleIndex">First selected triangle index.</param>
        /// <param name="secondTriangleIndex">Second selected triangle index.</param>
        public SoftwareAreaLight(float3 corner, float3 edge1, float3 edge2, float3 inwardNormal, float area, float3 emission, int firstTriangleIndex, int secondTriangleIndex) {
            Corner = corner;
            Edge1 = edge1;
            Edge2 = edge2;
            InwardNormal = inwardNormal;
            Area = area;
            Emission = emission;
            FirstTriangleIndex = firstTriangleIndex;
            SecondTriangleIndex = secondTriangleIndex;
        }
    }

    /// <summary>One affine placement of shared local geometry; no per-instance triangle copy.</summary>
    public readonly struct SoftwareGeometryInstance {
        public readonly float4x4 World;
        public readonly float4x4 Inverse;
        public readonly SoftwareBounds Bounds;
        public readonly int MeshIndex;
        public readonly int TriangleOffset;
        public readonly int TriangleCount;
        public readonly int WorldTriangleOffset;
        public readonly int MaterialOffset;
        public readonly Real Determinant;
        // Two full affine matrices (32), bounds (6), determinant (1), five Int32 indices.
        public static int OwnedBytes {
            get {
                int scalar = RealRepresentation.StorageBits / 8;
                int align = Math.Max(4, scalar);
                return ((39 * scalar + 20 + align - 1) / align) * align;
            }
        }
        public SoftwareGeometryInstance(float4x4 world, float4x4 inverse, SoftwareBounds bounds, int meshIndex, int triangleOffset, int triangleCount, int worldTriangleOffset, int materialOffset, Real determinant) {
            World = world;
            Inverse = inverse;
            Bounds = bounds;
            MeshIndex = meshIndex;
            TriangleOffset = triangleOffset;
            TriangleCount = triangleCount;
            WorldTriangleOffset = worldTriangleOffset;
            MaterialOffset = materialOffset;
            Determinant = determinant;
        }
    }

    /// <summary>
    /// Owns unique local mesh geometry, per-instance transforms/materials, shared mesh acceleration and one rectangular emitter.
    /// </summary>
    public sealed class SoftwareTraceScene : IDisposable {
        /// <summary>Owns the compact triangle array independently of borrowed model components and entity roots.</summary>
        [NativeOwnedMember]
        SoftwareTriangle[] TrianglesValue;

        /// <summary>Owns compact per-instance material values.</summary>
        [NativeOwnedMember]
        SoftwareMaterialData[] MaterialsValue;
        [NativeOwnedMember]
        SoftwareGeometryInstance[] InstancesValue;
        [NativeOwnedMember]
        SoftwareBvh[] MeshBvhsValue;
        public SoftwareGeometryInstance[] Instances => InstancesValue ?? Array.Empty<SoftwareGeometryInstance>();
        public SoftwareBvh[] MeshBvhs => MeshBvhsValue ?? Array.Empty<SoftwareBvh>();
        public int WorldTriangleCount { get; private set; }
        public long AccelerationOwnedBytes { get; private set; }

        /// <summary>
        /// Explicit owned bytes for one compact triangle element.
        /// </summary>
        public static int SoftwareTriangleBytes { get { return SoftwareTriangle.OwnedBytes; } }

        /// <summary>
        /// Explicit owned bytes for one compact material element.
        /// </summary>
        public const int SoftwareMaterialDataBytes = SoftwareMaterialData.OwnedBytes;

        /// <summary>
        /// Explicit owned bytes for one compact area-light element.
        /// </summary>
        public const int SoftwareAreaLightBytes = SoftwareAreaLight.OwnedBytes;

        /// <summary>
        /// Numerical tolerance used for geometric validation.
        /// </summary>
        const float GeometryTolerance = 0.0001f;

        /// <summary>
        /// Borrows the immutable local triangles stored once per unique mesh, in first-seen group order.
        /// </summary>
        public SoftwareTriangle[] Triangles => TrianglesValue ?? Array.Empty<SoftwareTriangle>();

        /// <summary>
        /// Stores compact per-instance material data.
        /// </summary>
        public SoftwareMaterialData[] Materials => MaterialsValue ?? Array.Empty<SoftwareMaterialData>();

        /// <summary>
        /// Stores the single derived rectangular area light.
        /// </summary>
        public SoftwareAreaLight AreaLight { get; }

        /// <summary>
        /// Gets the compact owned bytes retained after initialization.
        /// </summary>
        public long SteadyStateOwnedBytes { get; }

        /// <summary>
        /// Estimates the maximum concurrent payload of retained raw arrays, final compact arrays,
        /// validation indices and area-light candidate points during this scene's construction.
        /// Includes descriptors and mesh BVH arrays. Excludes object/allocator overhead, traversal containers, content caches and renderer/session
        /// allocations. This scoped payload estimate is not a measurement of total heap usage.
        /// </summary>
        public long InitializationPeakOwnedBytes { get; }

        /// <summary>
        /// Initializes one software trace scene from entities and an owned-asset source.
        /// </summary>
        /// <param name="entities">Entities whose attached software model components are consumed.</param>
        /// <param name="source">Source that returns owned raw model assets. Unique groups load in first-seen
        /// order before validation; with multiple invalid inputs, a later load failure precedes earlier model validation.</param>
        public SoftwareTraceScene(List<Entity> entities, ISoftwareModelAssetSource source) {
            if (entities == null) {
                throw new ArgumentNullException(nameof(entities));
            }
            if (source == null) {
                throw new ArgumentNullException(nameof(source));
            }

            List<ModelInstance> instances = new List<ModelInstance>();
            for (int entityIndex = 0; entityIndex < entities.Count; entityIndex++) {
                CollectInstances(entities[entityIndex], instances);
            }
            if (instances.Count == 0) {
                throw new InvalidOperationException("Software trace scenes require at least one SoftwareModelComponent.");
            }

            List<ModelGroup> groups = CreateStableGroups(instances, source);
            try {
                int triangleCount = 0;
                int materialCount = 0;
                long retainedRawOwnedBytes = 0;
                for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++) {
                    ModelAsset owned = groups[groupIndex].OwnedAsset;
                    if (owned != null) {
                        retainedRawOwnedBytes += ComputeRawOwnedBytes(owned);
                    }
                }
                long peakPayloadBytes = retainedRawOwnedBytes;
                for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++) {
                    ModelGroup group = groups[groupIndex];
                    ModelAsset owned = group.OwnedAsset;
                    ValidateModelAsset(owned, group);
                    int indexCount = owned.Indices16 != null && owned.Indices16.Length > 0 ? owned.Indices16.Length : owned.Indices32.Length;
                    triangleCount = CountInstanceElements(triangleCount, indexCount / 3, 1);
                    materialCount = CountInstanceElements(materialCount, owned.Submeshes.Length, group.Instances.Count);
                    peakPayloadBytes = Math.Max(peakPayloadBytes, retainedRawOwnedBytes + (long)indexCount * 4);
                }

                SoftwareTriangle[] triangles = new SoftwareTriangle[triangleCount];
                SoftwareGeometryInstance[] geometryInstances = new SoftwareGeometryInstance[instances.Count];
                SoftwareBvh[] meshBvhs = new SoftwareBvh[groups.Count];
                SoftwareMaterialData[] materials = new SoftwareMaterialData[materialCount];
                try {
                    long compactArrayBytes = (long)triangleCount * SoftwareTriangleBytes + (long)materialCount * SoftwareMaterialDataBytes
                        + (long)geometryInstances.Length * SoftwareGeometryInstance.OwnedBytes
                        + (long)meshBvhs.Length * System.Runtime.CompilerServices.Unsafe.SizeOf<IntPtr>();
                    int instanceCursor = 0;
                    int worldTriangleCursor = 0;
                    int emitterIndex = -1;
                    peakPayloadBytes = Math.Max(peakPayloadBytes, retainedRawOwnedBytes + compactArrayBytes);
                    int triangleCursor = 0;
                    int materialCursor = 0;
                    int emissiveComponentCount = 0;
                    EmitterInstance emitter = default(EmitterInstance);
                    for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++) {
                        ModelGroup group = groups[groupIndex];
                        ModelAsset owned = group.OwnedAsset;
                        try {
                            int triangleOffset = triangleCursor;
                            EmitLocalTriangles(owned, triangles, ref triangleCursor);
                            int meshTriangleCount = triangleCursor - triangleOffset;
                            meshBvhs[groupIndex] = SoftwareBvh.BuildRange(triangles, triangleOffset, meshTriangleCount);
                            AccelerationOwnedBytes += (long)meshBvhs[groupIndex].Nodes.Length * (6 * (RealRepresentation.StorageBits / 8) + 8)
                                + (long)meshBvhs[groupIndex].TriangleOrder.Length * 4;
                            for (int instanceIndex = 0; instanceIndex < group.Instances.Count; instanceIndex++) {
                                ModelInstance instance = group.Instances[instanceIndex];
                                int materialOffset = materialCursor;
                                EmitMaterials(instance.Component, materials, ref materialCursor, out bool isEmissive);
                                if (isEmissive) {
                                    emissiveComponentCount++;
                                }

                                geometryInstances[instanceCursor] = CreateGeometryInstance(instance.WorldTransform, triangles, triangleOffset, meshTriangleCount, groupIndex, materialOffset, worldTriangleCursor);
                                worldTriangleCursor = CountInstanceElements(worldTriangleCursor, meshTriangleCount, 1);
                                if (isEmissive) {
                                    emitter = new EmitterInstance(worldTriangleCursor - meshTriangleCount, meshTriangleCount);
                                    emitterIndex = instanceCursor;
                                }
                                instanceCursor++;
                            }
                        } finally {
                            NativeOwnership.DisposeAndRelease(ref group.OwnedAsset);
                        }
                    }

                    if (triangleCursor != triangleCount || materialCursor != materialCount) {
                        throw new InvalidOperationException("Software trace scene emitted element counts differ from the validated counts.");
                    }
                    if (emissiveComponentCount != 1) {
                        throw new InvalidOperationException($"Software trace scenes require exactly one emissive SoftwareModelComponent; found {emissiveComponentCount}.");
                    }

                    AreaLight = DeriveAreaLight(triangles, materials, geometryInstances, emitterIndex, emitter);
                    WorldTriangleCount = worldTriangleCursor;
                    SteadyStateOwnedBytes = compactArrayBytes + SoftwareAreaLightBytes + AccelerationOwnedBytes;
                    peakPayloadBytes += AccelerationOwnedBytes;
                    // TryCreateCandidate concurrently owns float3[3], [3], [4] and [4]. Those arrays
                    // end before the final area-light value is created; raw models are already released.
                    long candidatePointPayloadBytes = (3L + 3 + 4 + 4) * SoftwareTraceResolution.AccumulatorBytesPerPixel;
                    InitializationPeakOwnedBytes = Math.Max(peakPayloadBytes, Math.Max(SteadyStateOwnedBytes, compactArrayBytes + AccelerationOwnedBytes + candidatePointPayloadBytes));
                    NativeOwnership.Release(ref TrianglesValue);
                    TrianglesValue = triangles;
                    triangles = null;
                    NativeOwnership.Release(ref MaterialsValue);
                    MaterialsValue = materials;
                    materials = null;
                    InstancesValue = geometryInstances;
                    geometryInstances = null;
                    MeshBvhsValue = meshBvhs;
                    meshBvhs = null;
                } finally {
                    // Published arrays have been explicitly disarmed; rollback owns only non-null locals.
                    NativeOwnership.DisposeItemsAndRelease(ref meshBvhs);
                    NativeOwnership.Release(ref geometryInstances);
                    NativeOwnership.Release(ref materials);
                    NativeOwnership.Release(ref triangles);
                }
            } finally {
                DisposeGroupContainers(groups);
            }
        }

        /// <summary>
        /// Builds one software trace scene from entities and an owned-asset source.
        /// </summary>
        /// <param name="entities">Entities whose attached software model components are consumed.</param>
        /// <param name="source">Source that returns owned raw model assets.</param>
        /// <returns>A compact software trace scene.</returns>
        [NativeOwnedReturn]
        public static SoftwareTraceScene Build(List<Entity> entities, ISoftwareModelAssetSource source) {
            return new SoftwareTraceScene(entities, source);
        }

        /// <summary>
        /// Creates one software trace scene from entities and an owned-asset source.
        /// </summary>
        /// <param name="entities">Entities whose attached software model components are consumed.</param>
        /// <param name="source">Source that returns owned raw model assets.</param>
        /// <returns>A compact software trace scene.</returns>
        [NativeOwnedReturn]
        public static SoftwareTraceScene Create(List<Entity> entities, ISoftwareModelAssetSource source) {
            return new SoftwareTraceScene(entities, source);
        }

        /// <summary>Releases compact arrays exactly once; source entities, model components and loaded raw-model aliases remain outside this owner.</summary>
        public void Dispose() {
            NativeOwnership.DisposeItemsAndRelease(ref MeshBvhsValue);
            NativeOwnership.Release(ref InstancesValue);
            NativeOwnership.Release(ref TrianglesValue);
            NativeOwnership.Release(ref MaterialsValue);
        }

        /// <summary>
        /// Collects software model components from one entity and its initialized descendants.
        /// </summary>
        /// <param name="entity">Entity to inspect.</param>
        /// <param name="instances">Destination instance list.</param>
        static void CollectInstances(Entity entity, [NativeNoEscape] List<ModelInstance> instances) {
            if (entity == null) {
                throw new InvalidOperationException("Software trace scene entity entries cannot be null.");
            }

            List<Component> components = entity.Components;
            if (components != null) {
                for (int componentIndex = 0; componentIndex < components.Count; componentIndex++) {
                    if (components[componentIndex] is SoftwareModelComponent softwareComponent) {
                        if (softwareComponent.ModelReference == null) {
                            throw new InvalidOperationException("SoftwareModelComponent.ModelReference is required.");
                        }
                        instances.Add(new ModelInstance(entity, softwareComponent));
                    }
                }
            }

            List<Entity> children = entity.Children;
            if (children != null) {
                for (int childIndex = 0; childIndex < children.Count; childIndex++) {
                    CollectInstances(children[childIndex], instances);
                }
            }
        }

        /// <summary>
        /// Groups instances by stable source/provider/asset/path identity in first-seen order.
        /// </summary>
        /// <param name="instances">Instances to group.</param>
        /// <param name="source">Borrowed source loaded once for each new group; never retained.</param>
        /// <returns>Stable ordered groups retaining their unique raw models before validation.</returns>
        static List<ModelGroup> CreateStableGroups(List<ModelInstance> instances, [NativeNoEscape] ISoftwareModelAssetSource source) {
            List<ModelGroup> groups = new List<ModelGroup>();
            bool transferred = false;
            try {
                for (int instanceIndex = 0; instanceIndex < instances.Count; instanceIndex++) {
                    ModelInstance instance = instances[instanceIndex];
                    SceneAssetReference reference = instance.Component.ModelReference;
                    int matchingGroupIndex = -1;
                    for (int groupIndex = 0; groupIndex < groups.Count; groupIndex++) {
                        if (groups[groupIndex].Matches(reference)) {
                            matchingGroupIndex = groupIndex;
                            break;
                        }
                    }

                    if (matchingGroupIndex < 0) {
                        ModelGroup newGroup = new ModelGroup(reference, source);
                        bool grouped = false;
                        try {
                            newGroup.Instances.Add(instance);
                            groups.Add(newGroup);
                            grouped = true;
                        } finally {
                            if (!grouped) newGroup.Dispose();
                        }
                    } else {
                        groups[matchingGroupIndex].Instances.Add(instance);
                    }
                }
                transferred = true;
            } finally {
                if (!transferred) DisposeGroupContainers(groups);
            }
            return groups;
        }

        /// <summary>Releases each group's private borrowed-instance container before the owning group scope ends.</summary>
        /// <param name="groups">Groups whose instances remain owned by the separate root instance list.</param>
        static void DisposeGroupContainers([NativeNoEscape] List<ModelGroup> groups) {
            for (int index = 0; index < groups.Count; index++) {
                groups[index].Dispose();
            }
        }

        /// <summary>
        /// Validates one raw model and all instance material contracts before indexing its arrays.
        /// </summary>
        /// <param name="asset">Raw model asset to validate.</param>
        /// <param name="group">Instances that consume the model.</param>
        static void ValidateModelAsset(ModelAsset asset, ModelGroup group) {
            if (asset == null) {
                throw new InvalidOperationException("Software model source returned a null ModelAsset.");
            }
            if (asset.Positions == null || asset.Positions.Length == 0) {
                throw new InvalidOperationException("ModelAsset.Positions must be a non-empty array.");
            }
            bool hasIndices16 = asset.Indices16 != null && asset.Indices16.Length > 0;
            bool hasIndices32 = asset.Indices32 != null && asset.Indices32.Length > 0;
            if (hasIndices16 && hasIndices32) {
                throw new InvalidOperationException("ModelAsset must populate exactly one index width; both Indices16 and Indices32 are populated.");
            }
            if (!hasIndices16 && !hasIndices32) {
                throw new InvalidOperationException("ModelAsset must populate exactly one index width; neither Indices16 nor Indices32 is populated.");
            }
            int indexCount = hasIndices16 ? asset.Indices16.Length : asset.Indices32.Length;
            if (indexCount % 3 != 0) {
                throw new InvalidOperationException("ModelAsset index count must be divisible by three.");
            }
            if (asset.Submeshes == null || asset.Submeshes.Length == 0) {
                throw new InvalidOperationException("ModelAsset.Submeshes must be a non-empty array.");
            }

            int[] materialForIndex = new int[indexCount];
            for (int index = 0; index < materialForIndex.Length; index++) {
                materialForIndex[index] = -1;
            }
            for (int submeshIndex = 0; submeshIndex < asset.Submeshes.Length; submeshIndex++) {
                ModelSubmeshAsset submesh = asset.Submeshes[submeshIndex];
                if (submesh == null) {
                    throw new InvalidOperationException($"ModelAsset.Submeshes[{submeshIndex}] cannot be null.");
                }
                if (submesh.IndexStart < 0 || submesh.IndexStart % 3 != 0 || submesh.IndexCount <= 0 || submesh.IndexCount % 3 != 0 || submesh.IndexStart > indexCount - submesh.IndexCount) {
                    throw new InvalidOperationException($"ModelAsset.Submeshes[{submeshIndex}] has an invalid triangle-aligned index range.");
                }
                for (int index = submesh.IndexStart; index < submesh.IndexStart + submesh.IndexCount; index++) {
                    if (materialForIndex[index] >= 0) {
                        throw new InvalidOperationException($"ModelAsset.Submeshes overlap at index {index}.");
                    }
                    materialForIndex[index] = submeshIndex;
                }
            }
            for (int index = 0; index < materialForIndex.Length; index++) {
                if (materialForIndex[index] < 0) {
                    throw new InvalidOperationException($"ModelAsset.Submeshes do not cover index {index}.");
                }
                uint value = hasIndices16 ? asset.Indices16[index] : asset.Indices32[index];
                if (value >= asset.Positions.Length) {
                    throw new InvalidOperationException($"ModelAsset index {value} at position {index} is outside Positions.");
                }
            }

            for (int instanceIndex = 0; instanceIndex < group.Instances.Count; instanceIndex++) {
                SoftwareMaterial[] instanceMaterials = group.Instances[instanceIndex].Component.Materials;
                if (instanceMaterials == null || instanceMaterials.Length != asset.Submeshes.Length) {
                    throw new InvalidOperationException("SoftwareModelComponent.Materials must provide exactly one material for every ModelAsset submesh.");
                }
                for (int materialIndex = 0; materialIndex < instanceMaterials.Length; materialIndex++) {
                    if (instanceMaterials[materialIndex] == null) {
                        throw new InvalidOperationException($"SoftwareModelComponent.Materials[{materialIndex}] cannot be null.");
                    }
                }
            }
        }

        /// <summary>Accumulates validated per-instance element counts without truncating the final array length.</summary>
        /// <param name="current">Elements counted in previous groups.</param>
        /// <param name="perInstance">Elements emitted by each instance in this group.</param>
        /// <param name="instances">Number of instances sharing the validated model.</param>
        /// <returns>The exact count representable by the existing array contract.</returns>
        static int CountInstanceElements(int current, int perInstance, int instances) {
            long total = (long)current + (long)perInstance * instances;
            if (total > int.MaxValue) {
                throw new InvalidOperationException("Software trace scene element count exceeds the supported array length.");
            }
            return (int)total;
        }

        /// <summary>
        /// Emits one instance's compact material values and reports whether it emits.
        /// </summary>
        /// <param name="component">Authored component to flatten.</param>
        /// <param name="materials">Exact final material array.</param>
        /// <param name="materialCursor">Receives the next unwritten material index.</param>
        /// <param name="isEmissive">Receives whether any material emits.</param>
        static void EmitMaterials(SoftwareModelComponent component, SoftwareMaterialData[] materials, ref int materialCursor, out bool isEmissive) {
            isEmissive = false;
            if (component.Scattering == null || (component.Scattering.Length != 0 && component.Scattering.Length != component.Materials.Length)) {
                throw new InvalidOperationException("SoftwareModelComponent.Scattering must be empty or match the Materials array length.");
            }
            for (int materialIndex = 0; materialIndex < component.Materials.Length; materialIndex++) {
                SoftwareMaterial material = component.Materials[materialIndex];
                float3 emission = material.EmissionColor * material.EmissionStrength;
                SoftwareMaterialData compact;
                if (component.Scattering.Length == 0) {
                    compact = new SoftwareMaterialData(material.DiffuseColor, emission);
                } else {
                    SoftwareScatteringMaterial scattering = component.Scattering[materialIndex];
                    if (scattering == null) {
                        throw new InvalidOperationException("SoftwareModelComponent.Scattering entries cannot be null.");
                    }
                    compact = new SoftwareMaterialData(material.DiffuseColor, emission, scattering.Kind, scattering.ReflectionColor, scattering.IndexOfRefraction);
                }
                SoftwareSpecularScattering.ValidateMaterial(compact);
                if (materialCursor >= materials.Length) {
                    throw new InvalidOperationException("Software trace scene material emission exceeds the validated count.");
                }
                materials[materialCursor++] = compact;
                if (material.EmissionStrength > 0f && emission.LengthSquared() > GeometryTolerance * GeometryTolerance) {
                    isEmissive = true;
                }
            }
        }

        /// <summary>
        /// Emits local triangles once per unique asset, retaining submesh/index order.
        /// </summary>
        /// <param name="asset">Validated raw model.</param>
        /// <param name="triangles">Exact final triangle array.</param>
        /// <param name="triangleCursor">Receives the next unwritten triangle index.</param>
        static void EmitLocalTriangles([NativeNoEscape] ModelAsset asset, [NativeNoEscape] SoftwareTriangle[] triangles, ref int triangleCursor) {
            bool sixteen = asset.Indices16 != null && asset.Indices16.Length > 0;
            for (int submesh = 0; submesh < asset.Submeshes.Length; submesh++) {
                ModelSubmeshAsset range = asset.Submeshes[submesh];
                for (int index = range.IndexStart; index < range.IndexStart + range.IndexCount; index += 3) {
                    float3 p0 = asset.Positions[sixteen ? asset.Indices16[index] : asset.Indices32[index]];
                    float3 e1 = asset.Positions[sixteen ? asset.Indices16[index + 1] : asset.Indices32[index + 1]] - p0;
                    float3 e2 = asset.Positions[sixteen ? asset.Indices16[index + 2] : asset.Indices32[index + 2]] - p0;
                    float3 cross = float3.Cross(e1, e2);
                    if (!Finite(p0) || !Finite(e1) || !Finite(e2))
                        throw new InvalidOperationException("ModelAsset local triangle values must be finite.");
                    if (triangleCursor >= triangles.Length) throw new InvalidOperationException("Software trace scene triangle emission exceeds the validated count.");
                    triangles[triangleCursor++] = new SoftwareTriangle(p0, e1, e2, StableNormal(e1, e2), submesh);
                }
            }
        }

        static bool Finite(float3 value) { return RealEvaluation.IsFinite(value.X) && RealEvaluation.IsFinite(value.Y) && RealEvaluation.IsFinite(value.Z); }

        /// <summary>Normalizes scaled edges/cross products so local area need not fit a squared-area scalar.</summary>
        static float3 StableNormal(float3 first, float3 second) {
            float3 firstAbs = float3.Abs(first);
            Real firstScale = firstAbs.X > firstAbs.Y ? firstAbs.X : firstAbs.Y;
            firstScale = firstScale > firstAbs.Z ? firstScale : firstAbs.Z;
            float3 secondAbs = float3.Abs(second);
            Real secondScale = secondAbs.X > secondAbs.Y ? secondAbs.X : secondAbs.Y;
            secondScale = secondScale > secondAbs.Z ? secondScale : secondAbs.Z;
            if (firstScale <= 0f || secondScale <= 0f) return float3.Zero;
            float3 scaledFirst = new float3(first.X / firstScale, first.Y / firstScale, first.Z / firstScale);
            float3 scaledSecond = new float3(second.X / secondScale, second.Y / secondScale, second.Z / secondScale);
            float3 cross = float3.Cross(scaledFirst, scaledSecond);
            return StableUnitVector(cross);
        }

        /// <summary>Normalizes a finite direction without requiring its original squared length to be representable.</summary>
        static float3 StableUnitVector(float3 vector) {
            float3 absolute = float3.Abs(vector);
            Real scale = absolute.X > absolute.Y ? absolute.X : absolute.Y;
            scale = scale > absolute.Z ? scale : absolute.Z;
            if (scale <= 0f || !RealEvaluation.IsFinite(scale)) return float3.Zero;
            float3 scaled = new float3(vector.X / scale, vector.Y / scale, vector.Z / scale);
            return float3.Normalize(scaled);
        }

        static bool FiniteMatrix(float4x4 matrix) {
            return Finite(new float3(matrix.M11, matrix.M12, matrix.M13)) && Finite(new float3(matrix.M21, matrix.M22, matrix.M23))
                && Finite(new float3(matrix.M31, matrix.M32, matrix.M33)) && Finite(new float3(matrix.M41, matrix.M42, matrix.M43))
                && RealEvaluation.IsFinite(matrix.M14) && RealEvaluation.IsFinite(matrix.M24) && RealEvaluation.IsFinite(matrix.M34) && RealEvaluation.IsFinite(matrix.M44);
        }

        static SoftwareGeometryInstance CreateGeometryInstance(float4x4 world, [NativeNoEscape] SoftwareTriangle[] triangles, int start, int count, int mesh, int material, int identity) {
            if (!FiniteMatrix(world) || world.M14 != 0f || world.M24 != 0f || world.M34 != 0f || world.M44 != 1f)
                throw new InvalidOperationException("Software instance WorldTransformMatrix must be finite and affine.");
            Real determinant = (world.M11 * (world.M22 * world.M33 - world.M23 * world.M32)
                - world.M12 * (world.M21 * world.M33 - world.M23 * world.M31) + world.M13 * (world.M21 * world.M32 - world.M22 * world.M31));
            float4x4 inverse = float4x4.Identity;
            if (float4x4.TryInverseTranspose(ref world, out float4x4 inverseTranspose)) float4x4.Transpose(ref inverseTranspose, out inverse);
            else determinant = 0f;
            // Finite world triangles remain traceable even if determinant/inverse arithmetic cannot
            // represent this placement locally. Zero selects the allocation-free world-value path.
            if (!RealEvaluation.IsFinite(determinant) || !FiniteMatrix(inverse)) determinant = 0f;
            float3 minimum = new float3(float.PositiveInfinity), maximum = new float3(float.NegativeInfinity);
            for (int index = start; index < start + count; index++) {
                SoftwareTriangle local = triangles[index];
                float3 localCross = float3.Cross(local.Edge1, local.Edge2);
                RealEvaluation localAreaSquared = localCross.LengthSquared();
                if (!Finite(localCross) || !RealEvaluation.IsFinite(localAreaSquared) || localAreaSquared <= 0f) determinant = 0f;
                SoftwareTriangle value = TransformTriangle(local, world, material);
                float3 cross = float3.Cross(value.Edge1, value.Edge2);
                if (!Finite(value.P0) || !Finite(value.Edge1) || !Finite(value.Edge2) || !Finite(cross) || cross.LengthSquared() <= GeometryTolerance * GeometryTolerance)
                    throw new InvalidOperationException("ModelAsset triangle is degenerate after WorldTransformMatrix.");
                SoftwareBounds bounds = SoftwareBvh.ComputeTraversalBounds(value);
                minimum = float3.Min(minimum, bounds.Min); maximum = float3.Max(maximum, bounds.Max);
            }
            return new SoftwareGeometryInstance(world, inverse, new SoftwareBounds(minimum, maximum), mesh, start, count, identity, material, determinant);
        }

        static float3 TransformDirection(float3 vector, float4x4 matrix) {
            return new float3(vector.X * matrix.M11 + vector.Y * matrix.M21 + vector.Z * matrix.M31,
                vector.X * matrix.M12 + vector.Y * matrix.M22 + vector.Z * matrix.M32,
                vector.X * matrix.M13 + vector.Y * matrix.M23 + vector.Z * matrix.M33);
        }

        static SoftwareTriangle TransformTriangle(SoftwareTriangle triangle, float4x4 matrix, int materialOffset) {
            float3 p0 = TransformPoint(triangle.P0, matrix);
            float3 edge1 = TransformPoint(triangle.P0 + triangle.Edge1, matrix) - p0;
            float3 edge2 = TransformPoint(triangle.P0 + triangle.Edge2, matrix) - p0;
            return new SoftwareTriangle(p0, edge1, edge2, float3.Normalize(float3.Cross(edge1, edge2)), materialOffset + triangle.MaterialIndex);
        }

        /// <summary>Returns a transformed value without allocating or caching world geometry.</summary>
        public SoftwareTriangle GetWorldTriangle(int instanceIndex, int localTriangleIndex) {
            SoftwareGeometryInstance instance = InstancesValue[instanceIndex];
            if ((uint)localTriangleIndex >= (uint)instance.TriangleCount) throw new ArgumentOutOfRangeException(nameof(localTriangleIndex));
            return TransformTriangle(TrianglesValue[instance.TriangleOffset + localTriangleIndex], instance.World, instance.MaterialOffset);
        }

        /// <summary>Closest world hit over shared mesh BVHs. Scratch is borrowed and reused sequentially.</summary>
        public bool Intersect(ref SoftwareRay ray, float minimum, float maximum, [NativeNoEscape] int[] stack, out SoftwareHit hit, out int triangleIndex, out int materialIndex, bool shadow = false) {
            if (InstancesValue == null) throw new InvalidOperationException("The software trace scene has been disposed.");
            if (stack == null) throw new ArgumentNullException(nameof(stack));
            if (stack.Length < SoftwareBvh.TraversalStackCapacity) throw new ArgumentException("The traversal stack is smaller than the fixed BVH capacity.", nameof(stack));
            hit = default;
            triangleIndex = -1;
            materialIndex = -1;
            if (float.IsNaN(minimum) || float.IsNaN(maximum) || minimum > maximum || maximum < 0f) return false;
            for (int index = 0; index < InstancesValue.Length; index++) {
                SoftwareGeometryInstance instance = InstancesValue[index];
                SoftwareBounds bounds = instance.Bounds;
                if (!SoftwareBvh.IntersectBounds(ref ray, ref bounds, maximum)) continue;
                SoftwareHit candidate = default;
                int localIndex = -1;
                int skipFirst = shadow ? AreaLight.FirstTriangleIndex - instance.WorldTriangleOffset + instance.TriangleOffset : -1;
                int skipSecond = shadow ? AreaLight.SecondTriangleIndex - instance.WorldTriangleOffset + instance.TriangleOffset : -1;
                if (skipFirst < instance.TriangleOffset || skipFirst >= instance.TriangleOffset + instance.TriangleCount) skipFirst = -1;
                if (skipSecond < instance.TriangleOffset || skipSecond >= instance.TriangleOffset + instance.TriangleCount) skipSecond = -1;
                if (instance.Determinant == 0f) {
                    // A singular or numerically extreme placement can preserve valid triangles. Test values in world
                    // space without allocating a flattened mesh or changing the old acceptance rule.
                    for (int t = 0; t < instance.TriangleCount; t++) {
                        int absolute = instance.TriangleOffset + t;
                        if (absolute == skipFirst || absolute == skipSecond) continue;
                        SoftwareTriangle value = GetWorldTriangle(index, t);
                        if (SoftwareBvh.IntersectTriangle(ref ray, ref value, minimum, maximum, out SoftwareHit test)
                            && (localIndex < 0 || test.Distance < candidate.Distance)) {
                            candidate = test;
                            localIndex = absolute;
                        }
                    }
                } else {
                    SoftwareRay localRay = new SoftwareRay(TransformPoint(ray.Origin, instance.Inverse), TransformDirection(ray.Direction, instance.Inverse));
                    if (MeshBvhsValue[instance.MeshIndex].Intersect(TrianglesValue, ref localRay, minimum, maximum, stack, out SoftwareHit localHit, out localIndex, Math.Abs((float)instance.Determinant), skipFirst, skipSecond)) {
                        float3 normal = localHit.GeometricNormal;
                        float4x4 inverse = instance.Inverse;
                        float3 worldNormal = new float3(normal.X * inverse.M11 + normal.Y * inverse.M12 + normal.Z * inverse.M13,
                            normal.X * inverse.M21 + normal.Y * inverse.M22 + normal.Z * inverse.M23,
                            normal.X * inverse.M31 + normal.Y * inverse.M32 + normal.Z * inverse.M33);
                        worldNormal = StableUnitVector(worldNormal) * (instance.Determinant < 0f ? -1f : 1f);
                        candidate = new SoftwareHit(localHit.Distance, localHit.U, localHit.V, ray.Origin + ray.Direction * localHit.Distance, worldNormal);
                    }
                }
                int identity = instance.WorldTriangleOffset + localIndex - instance.TriangleOffset;
                if (localIndex >= 0 && (triangleIndex < 0 || candidate.Distance < maximum || (candidate.Distance == maximum && identity < triangleIndex))) {
                    maximum = candidate.Distance;
                    hit = candidate;
                    triangleIndex = identity;
                    materialIndex = instance.MaterialOffset + TrianglesValue[localIndex].MaterialIndex;
                }
            }
            return triangleIndex >= 0;
        }

        /// <summary>
        /// Derives one rectangular area light from the selected emissive component instance.
        /// </summary>
        /// <param name="triangles">Flattened scene triangles.</param>
        /// <param name="materials">Flattened scene materials.</param>
        /// <param name="emitter">Flattened emitter triangle range.</param>
        /// <returns>One compact rectangular area light.</returns>
        static SoftwareAreaLight DeriveAreaLight([NativeNoEscape] SoftwareTriangle[] triangles, [NativeNoEscape] SoftwareMaterialData[] materials, [NativeNoEscape] SoftwareGeometryInstance[] placements, int emitterIndex, EmitterInstance emitter) {
            int emitterEnd = emitter.TriangleOffset + emitter.TriangleCount;
            bool hasSceneInterior = false;
            float3 sceneMin = new float3(float.PositiveInfinity);
            float3 sceneMax = new float3(float.NegativeInfinity);
            for (int index = 0; index < placements.Length; index++) {
                if (index == emitterIndex) continue;
                sceneMin = float3.Min(sceneMin, placements[index].Bounds.Min);
                sceneMax = float3.Max(sceneMax, placements[index].Bounds.Max);
                hasSceneInterior = true;
            }
            SoftwareGeometryInstance placement = placements[emitterIndex];

            bool closedEmitter = emitter.TriangleCount > 2;
            if (closedEmitter && !hasSceneInterior) {
                throw new InvalidOperationException("Closed emissive geometry requires non-emitter scene triangles to define the scene interior.");
            }

            float3 sceneInteriorCenter = (sceneMin + sceneMax) * 0.5f;
            Candidate largestCandidate = default(Candidate);
            Candidate largestInwardCandidate = default(Candidate);
            int largestCandidateCount = 0;
            int largestInwardCandidateCount = 0;
            for (int first = emitter.TriangleOffset; first < emitterEnd; first++) {
                for (int second = first + 1; second < emitterEnd; second++) {
                    if (!TryCreateCandidate(EmitterTriangle(triangles, placement, first), EmitterTriangle(triangles, placement, second), first, second, out Candidate candidate)) {
                        continue;
                    }

                    SoftwareMaterialData firstCandidateMaterial = materials[EmitterTriangle(triangles, placement, first).MaterialIndex];
                    SoftwareMaterialData secondCandidateMaterial = materials[EmitterTriangle(triangles, placement, second).MaterialIndex];
                    if (!IsUsableEmission(firstCandidateMaterial.Emission) || !IsUsableEmission(secondCandidateMaterial.Emission) || !NearlyEqual(firstCandidateMaterial.Emission, secondCandidateMaterial.Emission)) {
                        continue;
                    }

                    float3 faceCenter = (EmitterTriangle(triangles, placement, first).Centroid + EmitterTriangle(triangles, placement, second).Centroid) * 0.5f;
                    candidate.IsInward = hasSceneInterior && float3.Dot(candidate.Normal, sceneInteriorCenter - faceCenter) > GeometryTolerance;
                    if (!largestCandidate.IsValid || candidate.Area > largestCandidate.Area + GeometryTolerance) {
                        largestCandidate = candidate;
                        largestCandidateCount = 1;
                        largestInwardCandidate = candidate.IsInward ? candidate : default(Candidate);
                        largestInwardCandidateCount = candidate.IsInward ? 1 : 0;
                    } else if (Math.Abs(largestCandidate.Area - candidate.Area) <= GeometryTolerance) {
                        largestCandidateCount++;
                        if (candidate.IsInward) {
                            if (!largestInwardCandidate.IsValid) {
                                largestInwardCandidate = candidate;
                            }
                            largestInwardCandidateCount++;
                        }
                    }
                }
            }

            Candidate best;
            if (closedEmitter) {
                if (!largestCandidate.IsValid || largestInwardCandidateCount != 1) {
                    throw new InvalidOperationException("Closed emissive geometry must contain exactly one largest rectangular face oriented toward the non-emitter scene interior.");
                }
                best = largestInwardCandidate;
            } else {
                if (!largestCandidate.IsValid || largestCandidateCount != 1) {
                    throw new InvalidOperationException("Emissive geometry must contain exactly one unambiguous rectangular triangle pair.");
                }
                best = largestCandidate;
            }
            SoftwareMaterialData firstMaterial = materials[EmitterTriangle(triangles, placement, best.FirstTriangle).MaterialIndex];
            SoftwareMaterialData secondMaterial = materials[EmitterTriangle(triangles, placement, best.SecondTriangle).MaterialIndex];
            if (!NearlyEqual(firstMaterial.Emission, secondMaterial.Emission)) {
                throw new InvalidOperationException("Selected emissive rectangle triangles must share one emission value.");
            }

            float3 lightNormal = best.Normal;
            if (!closedEmitter && hasSceneInterior) {
                float3 faceCenter = (EmitterTriangle(triangles, placement, best.FirstTriangle).Centroid + EmitterTriangle(triangles, placement, best.SecondTriangle).Centroid) * 0.5f;
                if (float3.Dot(lightNormal, sceneInteriorCenter - faceCenter) < -GeometryTolerance) {
                    lightNormal = new float3(-lightNormal.X, -lightNormal.Y, -lightNormal.Z);
                }
            }
            return new SoftwareAreaLight(best.Corner, best.Edge1, best.Edge2, lightNormal, best.Area, firstMaterial.Emission, best.FirstTriangle, best.SecondTriangle);
        }

        /// <summary>
        /// Determines whether one compact emission value is finite and physically usable.
        /// </summary>
        /// <param name="emission">Pre-multiplied emission to validate.</param>
        /// <returns>True when emission is non-negative and greater than the geometric tolerance.</returns>
        static SoftwareTriangle EmitterTriangle([NativeNoEscape] SoftwareTriangle[] triangles, SoftwareGeometryInstance instance, int identity) {
            return TransformTriangle(triangles[instance.TriangleOffset + identity - instance.WorldTriangleOffset], instance.World, instance.MaterialOffset);
        }

        static bool IsUsableEmission(float3 emission) {
            return float.IsFinite((float)(emission.X)) && float.IsFinite((float)(emission.Y)) && float.IsFinite((float)(emission.Z)) && emission.X >= 0f && emission.Y >= 0f && emission.Z >= 0f && emission.LengthSquared() > GeometryTolerance * GeometryTolerance;
        }

        /// <summary>
        /// Attempts to combine two coplanar triangles into one rectangle candidate.
        /// </summary>
        /// <param name="first">First triangle.</param>
        /// <param name="second">Second triangle.</param>
        /// <param name="firstIndex">First triangle index.</param>
        /// <param name="secondIndex">Second triangle index.</param>
        /// <param name="candidate">Receives the rectangle candidate.</param>
        /// <returns>True when the triangles form a non-degenerate rectangle.</returns>
        static bool TryCreateCandidate(SoftwareTriangle first, SoftwareTriangle second, int firstIndex, int secondIndex, out Candidate candidate) {
            candidate = default(Candidate);
            if (float3.Dot(first.GeometricNormal, second.GeometricNormal) < 1f - GeometryTolerance) {
                return false;
            }
            if (Math.Abs((double)(float3.Dot(first.GeometricNormal, second.P0 - first.P0))) > GeometryTolerance) {
                return false;
            }

            float3[] firstPoints = new float3[3];
            firstPoints[0] = first.P0;
            firstPoints[1] = first.P0 + first.Edge1;
            firstPoints[2] = first.P0 + first.Edge2;
            float3[] secondPoints = new float3[3];
            secondPoints[0] = second.P0;
            secondPoints[1] = second.P0 + second.Edge1;
            secondPoints[2] = second.P0 + second.Edge2;
            float3[] points = new float3[4];
            int pointCount = 0;
            int sharedCount = 0;
            for (int firstPointIndex = 0; firstPointIndex < 3; firstPointIndex++) {
                bool found = false;
                for (int secondPointIndex = 0; secondPointIndex < 3; secondPointIndex++) {
                    if (NearlyEqual(firstPoints[firstPointIndex], secondPoints[secondPointIndex])) {
                        sharedCount++;
                        found = true;
                        break;
                    }
                }
                if (!found) {
                    if (pointCount >= points.Length) {
                        return false;
                    }
                    points[pointCount++] = firstPoints[firstPointIndex];
                }
            }
            for (int secondPointIndex = 0; secondPointIndex < 3; secondPointIndex++) {
                bool found = false;
                for (int firstPointIndex = 0; firstPointIndex < 3; firstPointIndex++) {
                    if (NearlyEqual(secondPoints[secondPointIndex], firstPoints[firstPointIndex])) {
                        found = true;
                        break;
                    }
                }
                if (!found) {
                    if (pointCount >= points.Length) {
                        return false;
                    }
                    points[pointCount++] = secondPoints[secondPointIndex];
                }
            }
            if (sharedCount != 2 || pointCount != 2) {
                return false;
            }

            float3[] corners = new float3[4];
            int cornerCount = 0;
            for (int sourcePointIndex = 0; sourcePointIndex < 3 + 3; sourcePointIndex++) {
                float3 sourcePoint = sourcePointIndex < 3 ? firstPoints[sourcePointIndex] : secondPoints[sourcePointIndex - 3];
                bool alreadyAdded = false;
                for (int existingIndex = 0; existingIndex < cornerCount; existingIndex++) {
                    if (NearlyEqual(corners[existingIndex], sourcePoint)) {
                        alreadyAdded = true;
                        break;
                    }
                }
                if (!alreadyAdded && cornerCount < corners.Length) {
                    corners[cornerCount++] = sourcePoint;
                }
            }
            if (cornerCount != 4) {
                return false;
            }
            for (int cornerIndex = 0; cornerIndex < cornerCount; cornerIndex++) {
                float3 corner = corners[cornerIndex];
                int firstOtherIndex = -1;
                int secondOtherIndex = -1;
                for (int otherIndex = 0; otherIndex < 4; otherIndex++) {
                    bool isCorner = false;
                    if (isCorner || NearlyEqual(corner, corners[otherIndex])) {
                        continue;
                    }
                    if (firstOtherIndex < 0) {
                        firstOtherIndex = otherIndex;
                    } else {
                        secondOtherIndex = otherIndex;
                        break;
                    }
                }
                if (firstOtherIndex < 0 || secondOtherIndex < 0) {
                    continue;
                }
                float3 edge1 = corners[firstOtherIndex] - corner;
                float3 edge2 = corners[secondOtherIndex] - corner;
                float edge1Length = (float)(edge1.Length());
                float edge2Length = (float)(edge2.Length());
                if (edge1Length <= GeometryTolerance || edge2Length <= GeometryTolerance || Math.Abs((double)(float3.Dot(edge1, edge2))) > GeometryTolerance * edge1Length * edge2Length) {
                    continue;
                }
                float3 expectedOpposite = corner + edge1 + edge2;
                bool foundOpposite = false;
                for (int otherIndex = 0; otherIndex < cornerCount; otherIndex++) {
                    if (otherIndex != cornerIndex && otherIndex != firstOtherIndex && otherIndex != secondOtherIndex && NearlyEqual(corners[otherIndex], expectedOpposite)) {
                        foundOpposite = true;
                        break;
                    }
                }
                if (!foundOpposite) {
                    continue;
                }
                float3 rectangleNormal = float3.Normalize(float3.Cross(edge1, edge2));
                if (float3.Dot(rectangleNormal, first.GeometricNormal) < 0f) {
                    float3 swap = edge1;
                    edge1 = edge2;
                    edge2 = swap;
                }
                candidate = new Candidate {
                    IsValid = true,
                    IsInward = false,
                    Corner = corner,
                    Edge1 = edge1,
                    Edge2 = edge2,
                    Normal = first.GeometricNormal,
                    Area = (float)(edge1.Length() * edge2.Length()),
                    FirstTriangle = firstIndex,
                    SecondTriangle = secondIndex
                };
                return true;
            }
            return false;
        }

        /// <summary>
        /// Transforms one point with full row-vector affine matrix math.
        /// </summary>
        /// <param name="point">Source point.</param>
        /// <param name="matrix">World transform matrix.</param>
        /// <returns>Transformed point.</returns>
        static float3 TransformPoint(float3 point, float4x4 matrix) {
            return new float3(
                point.X * matrix.M11 + point.Y * matrix.M21 + point.Z * matrix.M31 + matrix.M41,
                point.X * matrix.M12 + point.Y * matrix.M22 + point.Z * matrix.M32 + matrix.M42,
                point.X * matrix.M13 + point.Y * matrix.M23 + point.Z * matrix.M33 + matrix.M43);
        }

        /// <summary>
        /// Computes a deterministic estimate of raw owned bytes present during one load.
        /// </summary>
        /// <param name="asset">Raw model asset.</param>
        /// <returns>Estimated raw owned bytes.</returns>
        static long ComputeRawOwnedBytes(ModelAsset asset) {
            long bytes = 0;
            if (asset.Positions != null) {
                bytes += (long)asset.Positions.Length * 12;
            }
            if (asset.Normals != null) {
                bytes += (long)asset.Normals.Length * 12;
            }
            if (asset.TexCoords != null) {
                bytes += (long)asset.TexCoords.Length * 8;
            }
            if (asset.Indices16 != null) {
                bytes += (long)asset.Indices16.Length * 2;
            }
            if (asset.Indices32 != null) {
                bytes += (long)asset.Indices32.Length * 4;
            }
            if (asset.Submeshes != null) {
                bytes += (long)asset.Submeshes.Length * 12;
            }
            return bytes;
        }

        /// <summary>
        /// Compares two vectors using the scene geometric tolerance.
        /// </summary>
        /// <param name="first">First vector.</param>
        /// <param name="second">Second vector.</param>
        /// <returns>True when all components are within tolerance.</returns>
        static bool NearlyEqual(float3 first, float3 second) {
            return Math.Abs((double)(first.X - second.X)) <= GeometryTolerance && Math.Abs((double)(first.Y - second.Y)) <= GeometryTolerance && Math.Abs((double)(first.Z - second.Z)) <= GeometryTolerance;
        }

        /// <summary>
        /// Stores one attached component together with its copied world transform.
        /// </summary>
        sealed class ModelInstance {
            /// <summary>
            /// Entity owning the component.
            /// </summary>
            public readonly Entity OwnerEntity;
            /// <summary>
            /// Attached authored software model component.
            /// </summary>
            public readonly SoftwareModelComponent Component;
            /// <summary>
            /// World transform captured before raw model ingestion.
            /// </summary>
            public readonly float4x4 WorldTransform;

            /// <summary>
            /// Initializes one model instance.
            /// </summary>
            /// <param name="entity">Owning entity.</param>
            /// <param name="component">Attached software component.</param>
            public ModelInstance(Entity entity, SoftwareModelComponent component) {
                OwnerEntity = entity;
                Component = component;
                WorldTransform = entity.WorldTransformMatrix;
            }
        }

        /// <summary>
        /// Stores one stable identity group and its ordered instances.
        /// </summary>
        sealed class ModelGroup : IDisposable {
            /// <summary>
            /// Stable reference represented by this group.
            /// </summary>
            public readonly SceneAssetReference Reference;
            /// <summary>
            /// Instances in first-seen entity/component order.
            /// </summary>
            [NativeOwnedMember]
            public List<ModelInstance> Instances = new List<ModelInstance>();
            /// <summary>Unique raw model retained from counting until its instances have been emitted.</summary>
            [NativeOwnedMember]
            public ModelAsset OwnedAsset;

            /// <summary>
            /// Initializes one identity group.
            /// </summary>
            /// <param name="reference">Stable group reference.</param>
            /// <param name="source">Borrowed source from which the fresh group takes its one owned raw model.</param>
            public ModelGroup(SceneAssetReference reference, [NativeNoEscape] ISoftwareModelAssetSource source) {
                Reference = reference;
                bool initialized = false;
                try {
                    OwnedAsset = source.LoadOwned(reference);
                    initialized = true;
                } finally {
                    if (!initialized) Dispose();
                }
            }

            /// <summary>Releases any unconsumed raw model and this private borrowed-instance container.</summary>
            public void Dispose() {
                NativeOwnership.DisposeAndRelease(ref OwnedAsset);
                NativeOwnership.Release(ref Instances);
            }

            /// <summary>
            /// Determines whether a reference has the same stable group identity.
            /// </summary>
            /// <param name="reference">Reference to compare.</param>
            /// <returns>True when source, provider, asset, and path all match.</returns>
            public bool Matches(SceneAssetReference reference) {
                return Reference.SourceKind == reference.SourceKind && string.Equals(Reference.ProviderId, reference.ProviderId, StringComparison.Ordinal) && string.Equals(Reference.AssetId, reference.AssetId, StringComparison.Ordinal) && string.Equals(Reference.RelativePath, reference.RelativePath, StringComparison.Ordinal);
            }
        }

        /// <summary>
        /// Stores the flattened triangle range for one emissive component instance.
        /// </summary>
        readonly struct EmitterInstance {
            /// <summary>
            /// First flattened triangle index.
            /// </summary>
            public readonly int TriangleOffset;
            /// <summary>
            /// Number of flattened triangles.
            /// </summary>
            public readonly int TriangleCount;

            /// <summary>
            /// Initializes one emitter range.
            /// </summary>
            /// <param name="triangleOffset">First flattened triangle index.</param>
            /// <param name="triangleCount">Flattened triangle count.</param>
            public EmitterInstance(int triangleOffset, int triangleCount) {
                TriangleOffset = triangleOffset;
                TriangleCount = triangleCount;
            }
        }

        /// <summary>
        /// Stores one candidate rectangle during emitter selection.
        /// </summary>
        struct Candidate {
            /// <summary>Whether this candidate has valid rectangle geometry.</summary>
            public bool IsValid;
            /// <summary>Whether this candidate is oriented toward the containing box.</summary>
            public bool IsInward;
            /// <summary>Rectangle corner.</summary>
            public float3 Corner;
            /// <summary>First rectangle edge.</summary>
            public float3 Edge1;
            /// <summary>Second rectangle edge.</summary>
            public float3 Edge2;
            /// <summary>Rectangle inward normal.</summary>
            public float3 Normal;
            /// <summary>Rectangle area.</summary>
            public float Area;
            /// <summary>First selected triangle index.</summary>
            public int FirstTriangle;
            /// <summary>Second selected triangle index.</summary>
            public int SecondTriangle;
        }
    }
}
