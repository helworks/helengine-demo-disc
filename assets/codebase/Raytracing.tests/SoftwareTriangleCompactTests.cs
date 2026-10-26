using System;
using System.Runtime.CompilerServices;
using DemoDisc.Raytracing;
using helengine;

namespace DemoDisc.Raytracing.tests {
    /// <summary>Checks compact geometry storage and conservative derived metadata against actual ray traversal.</summary>
    public sealed class SoftwareTriangleCompactTests {
        [Fact]
        public void Stored_triangle_payload_is_52_bytes_at_real32() {
            int expected = RealRepresentation.StorageBits == 16 ? 28 : RealRepresentation.StorageBits == 32 ? 52 : 104;
            Assert.Equal(expected, Unsafe.SizeOf<SoftwareTriangle>());
            Assert.Equal(expected, SoftwareTriangle.OwnedBytes);
        }

        [Theory]
        [InlineData(16777216f, 1f)]
        [InlineData(-16777216f, -1f)]
        [InlineData(1f, 0.000000059604644775390625f)]
        [InlineData(-1f, -0.000000059604644775390625f)]
        public void Bounds_enclose_exact_edge_endpoints_when_addition_rounds(float origin, float edge) {
            SoftwareTriangle triangle = Make(new float3(origin, 0, 0), new float3(edge, 1, 0), new float3(0, 0, 1));
            double exactEnd = (double)origin + edge;
            Assert.True((double)triangle.BoundsMin.X <= Math.Min(origin, exactEnd));
            Assert.True((double)triangle.BoundsMax.X >= Math.Max(origin, exactEnd));
        }

        [Fact]
        public void Zero_and_subnormal_bounds_remain_finite_and_conservative() {
            SoftwareTriangle triangle = Make(float3.Zero, new float3(float.Epsilon, 0, 0), new float3(0, float.Epsilon, 0));
            Assert.True((double)triangle.BoundsMin.X < 0);
            Assert.True((double)triangle.BoundsMax.X >= float.Epsilon);
            Assert.True(double.IsFinite((double)triangle.BoundsMin.X));
            Assert.True(double.IsFinite((double)triangle.BoundsMax.X));
        }

        [Fact]
        public void Large_finite_geometry_does_not_overflow_centroid_or_expand_bounds_to_infinity() {
            float quarter = float.MaxValue / 4f;
            SoftwareTriangle triangle = Make(new float3(float.MaxValue, 0, 0), new float3(-quarter, 1, 0), new float3(-quarter, 0, 1));
            Assert.True(double.IsFinite((double)triangle.Centroid.X));
            Assert.True(double.IsFinite((double)triangle.BoundsMin.X));
            Assert.True(double.IsFinite((double)triangle.BoundsMax.X));
            Assert.Equal((double)float.MaxValue, (double)triangle.BoundsMax.X);
        }

        [Fact]
        public void Recomputed_properties_preserve_stored_geometry_normal_and_material() {
            float3 p0 = new float3(2, 3, 4);
            float3 e1 = new float3(6, 0, 0);
            float3 e2 = new float3(0, 3, 0);
            SoftwareTriangle triangle = Make(p0, e1, e2);
            Assert.Equal(p0, triangle.P0);
            Assert.Equal(e1, triangle.Edge1);
            Assert.Equal(e2, triangle.Edge2);
            Assert.Equal(float3.UnitZ, triangle.GeometricNormal);
            Assert.Equal(7, triangle.MaterialIndex);
            Assert.Equal(new float3(4, 4, 4), triangle.Centroid);
        }

        [Theory]
        [InlineData(0f, 1f)]
        [InlineData(16777216f, 2f)]
        [InlineData(-16777216f, 2f)]
        public void Bvh_and_scalar_oracle_agree_on_grazing_vertex_and_nearest_hit(float offset, float size) {
            SoftwareTriangle[] triangles = {
                Make(new float3(offset, 0, 2), new float3(size, 0, 0), new float3(0, size, 0)),
                Make(new float3(offset, 0, 5), new float3(size, 0, 0), new float3(0, size, 0)),
                Make(new float3(offset, 0, -2), new float3(size, 0, 0), new float3(0, size, 0)),
                Make(new float3(offset, 0, -4), new float3(size, 0, 0), new float3(0, size, 0)),
                Make(new float3(offset, 0, -6), new float3(size, 0, 0), new float3(0, size, 0))
            };
            SoftwareRay ray = new SoftwareRay(new float3(offset, 0, 10), -float3.UnitZ);
            int expectedIndex = -1;
            float nearest = 100f;
            for (int i = 0; i < triangles.Length; i++) {
                if (SoftwareBvh.IntersectTriangle(ref ray, ref triangles[i], 0, nearest, out SoftwareHit hit)) {
                    expectedIndex = i;
                    nearest = hit.Distance;
                }
            }
            using SoftwareBvh bvh = SoftwareBvh.Build(triangles);
            Assert.True(bvh.Intersect(triangles, ref ray, 0, 100, new int[SoftwareBvh.TraversalStackCapacity], out SoftwareHit actual, out int actualIndex));
            Assert.Equal(1, expectedIndex);
            Assert.Equal(expectedIndex, actualIndex);
            Assert.Equal(nearest, actual.Distance);
            foreach (SoftwareBvhNode node in bvh.Nodes) {
                Assert.True(double.IsFinite((double)node.Bounds.Min.X));
                Assert.True(double.IsFinite((double)node.Bounds.Max.X));
            }
        }

        /// <summary>The BVH must not cull a grazing hit that the unchanged scalar barycentric tolerance accepts.</summary>
        [Theory]
        [InlineData(1f)]
        [InlineData(10000f)]
        public void Bvh_encloses_the_scalar_kernels_existing_barycentric_tolerance(float scale) {
            SoftwareTriangle[] triangles = { Make(float3.Zero, new float3(scale, 0, 0), new float3(0, scale, 0)) };
            SoftwareRay ray = new SoftwareRay(new float3(-scale * 0.0000005f, scale * 0.25f, 1), -float3.UnitZ);
            Assert.True(SoftwareBvh.IntersectTriangle(ref ray, ref triangles[0], 0, 10, out SoftwareHit expected));
            using SoftwareBvh bvh = SoftwareBvh.Build(triangles);
            Assert.True(bvh.Intersect(triangles, ref ray, 0, 10, new int[SoftwareBvh.TraversalStackCapacity], out SoftwareHit actual, out int index));
            Assert.Equal(0, index);
            Assert.Equal(expected.Distance, actual.Distance);
        }

        [Fact]
        public void Bvh_rejects_effective_endpoint_overflow_explicitly() {
            SoftwareTriangle[] triangles = { Make(new float3(float.MaxValue, 0, 0), new float3(float.MaxValue, 1, 0), new float3(0, 0, 1)) };
            Assert.Throws<ArgumentOutOfRangeException>(() => SoftwareBvh.Build(triangles));
        }

        static SoftwareTriangle Make(float3 p0, float3 edge1, float3 edge2) {
            return new SoftwareTriangle(p0, edge1, edge2, float3.UnitZ, 7);
        }
    }
}
