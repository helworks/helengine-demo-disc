using System;
using DemoDisc.Raytracing;
using helengine;

namespace DemoDisc.Raytracing.tests {
    /// <summary>Checks disposal of authored nested material values without taking ownership of the model reference.</summary>
    public sealed class SoftwareModelComponentTests {
        /// <summary>A group's private container releases independently of the root-owned borrowed instances.</summary>
        [Fact]
        public void Group_container_disposal_is_idempotent_and_does_not_consume_borrowed_instances() {
            Type groupType = typeof(SoftwareTraceScene).GetNestedType("ModelGroup", System.Reflection.BindingFlags.NonPublic);
            Type instanceType = typeof(SoftwareTraceScene).GetNestedType("ModelInstance", System.Reflection.BindingFlags.NonPublic);
            object borrowed = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(instanceType);
            SceneAssetReference reference = SceneAssetReferenceFactory.CreateFileSystemModel("cooked/cpu-models/cube.hasset");
            FakeSoftwareModelAssetSource source = new FakeSoftwareModelAssetSource();
            source.Register(reference, () => new ModelAsset { Positions = new[] { float3.Zero } });
            object group = Activator.CreateInstance(groupType, reference, source);
            System.Reflection.FieldInfo field = groupType.GetField("Instances");
            System.Collections.IList container = (System.Collections.IList)field.GetValue(group);
            container.Add(borrowed);
            object[] rootOwner = new[] { borrowed };

            ((IDisposable)group).Dispose();
            ((IDisposable)group).Dispose();

            Assert.Null(field.GetValue(group));
            Assert.Same(borrowed, Assert.Single(rootOwner));
            Assert.Same(borrowed, Assert.Single(container));
            Assert.Null(groupType.GetField("OwnedAsset").GetValue(group));
            Assert.Equal(1, source.LoadCount);
            Assert.Equal(1, source.DisposedCount);
        }

        /// <summary>Releases populated nested values once while retaining the borrowed model identity.</summary>
        [Fact]
        public void Dispose_releases_nested_materials_and_preserves_borrowed_model_reference() {
            SceneAssetReference reference = SceneAssetReferenceFactory.CreateFileSystemModel("cooked/cpu-models/cube.hasset");
            SoftwareModelComponent component = new SoftwareModelComponent {
                ModelReference = reference,
                Materials = new[] { new SoftwareMaterial(), new SoftwareMaterial() },
                Scattering = new[] { new SoftwareScatteringMaterial(), new SoftwareScatteringMaterial() }
            };

            component.Dispose();
            component.Dispose();

            Assert.Empty(component.Materials ?? Array.Empty<SoftwareMaterial>());
            Assert.Empty(component.Scattering ?? Array.Empty<SoftwareScatteringMaterial>());
            Assert.Same(reference, component.ModelReference);
        }

        /// <summary>Disposal accepts both absent and empty optional nested payloads.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Dispose_accepts_empty_or_absent_nested_payloads(bool absent) {
            SoftwareModelComponent component = new SoftwareModelComponent();
            if (absent) {
                component.Materials = null;
                component.Scattering = null;
            }

            component.Dispose();
            component.Dispose();

            Assert.Empty(component.Materials ?? Array.Empty<SoftwareMaterial>());
            Assert.Empty(component.Scattering ?? Array.Empty<SoftwareScatteringMaterial>());
        }
    }
}
