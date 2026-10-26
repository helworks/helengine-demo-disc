using System.Reflection;
using DemoDisc.menu;
using helengine;

namespace DemoDisc.tests {
    /// <summary>Verifies menu scrolling measures authored item rows even when lifecycle callbacks insert scrollbar children first.</summary>
    public sealed class MenuScrollStepTests : IDisposable {
        /// <summary>Owns the real runtime entities and scrollbar lifecycle exercised by each test.</summary>
        readonly Core CoreValue;

        /// <summary>Creates a runtime core without rendering or external input.</summary>
        public MenuScrollStepTests() {
            CoreValue = new Core(new CoreInitializationOptions {
                ContentStreamSource = new HostFileSystemContentStreamSource(AppContext.BaseDirectory)
            });
            CoreValue.Initialize(null, null, null, new PlatformInfo("test", "test-version"));
        }

        /// <summary>Releases all entities and component-owned scrollbar subtrees.</summary>
        public void Dispose() {
            CoreValue.Dispose();
        }

        /// <summary>Checks cooked and authored row pitches, with and without the real scrollbar inserted ahead of rows.</summary>
        /// <param name="pitch">Distance between two actual menu rows in their current local coordinate space.</param>
        /// <param name="showScrollBar">Whether the scroll component inserts its real runtime child before the rows.</param>
        [Theory]
        [InlineData(36.666668f, true)]
        [InlineData(110f, true)]
        [InlineData(36.666668f, false)]
        public void Scroll_uses_menu_row_pitch_instead_of_scrollbar_child(float pitch, bool showScrollBar) {
            Entity root = CreateItemsRoot(showScrollBar);
            AddRow(root, 0f, 28);
            AddRow(root, pitch, 28);
            if (showScrollBar) {
                Assert.IsType<ScrollBarComponent>(root.Children[0].Components[0]);
                Assert.Equal(3, root.Children.Count);
            }

            for (int offset = 1; offset <= 7; offset++) {
                ApplyOffset(root, offset);
                Assert.Equal(-offset * pitch, (float)root.LocalPosition.Y, 3);
            }
        }

        /// <summary>Keeps the existing one-row background-height fallback in cooked pixels, ignoring the injected scrollbar.</summary>
        /// <param name="showScrollBar">Whether a runtime scrollbar precedes the single authored row.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Single_row_fallback_uses_that_rows_background_height(bool showScrollBar) {
            Entity root = CreateItemsRoot(showScrollBar);
            AddRow(root, 0f, 28);

            ApplyOffset(root, 1);

            Assert.Equal(-28f, (float)root.LocalPosition.Y);
        }

        /// <summary>Uses real entity detach/attach callbacks and the scene publication boundary to repeat native-owned menu binding.</summary>
        [Fact]
        public void Menu_detach_rebind_and_final_dispose_release_owned_wrappers_but_keep_scene_references_alive() {
            Entity root = NewEntity();
            Entity panel = NewEntity();
            root.AddChild(panel);
            MenuPanelComponent panelMetadata = new MenuPanelComponent { PanelId = "main" };
            panel.AddComponent(panelMetadata);
            Entity viewport = NewEntity();
            viewport.AddComponent(new ClipRectComponent { Size = new int2(160, 210) });
            panel.AddChild(viewport);
            Entity items = CreateItemsRoot(false);
            viewport.AddChild(items);
            ScrollComponent scroll = items.Components.OfType<ScrollComponent>().Single();
            for (int i = 0; i < 44; i++) {
                AddRow(items, i * 36f, 28);
                MenuItemComponent metadata = items.Children[i].Components.OfType<MenuItemComponent>().Single();
                metadata.PanelId = "main";
                metadata.ItemId = "row-" + i;
            }
            MenuComponent menu = new MenuComponent { InitialPanelId = "main" };
            root.AddComponent(menu);
            root.InitializeHierarchy();
            for (int iteration = 0; iteration < 3; iteration++) {
                menu.ScenePrepared(root);
                Assert.True(menu.IsInitialized);
                System.Collections.IList runtimes = MenuContainers(menu, "PanelRuntimes");
                object panelRuntime = Assert.Single(runtimes.Cast<object>());
                System.Reflection.PropertyInfo ownedItems = panelRuntime.GetType().GetProperty("Items");
                Assert.Equal(44, ((Array)ownedItems.GetValue(panelRuntime)).Length);
                root.RemoveComponent(menu);
                Assert.False(menu.IsInitialized);
                Assert.Empty((Array)ownedItems.GetValue(panelRuntime));
                Assert.Empty(runtimes);
                Assert.Same(panel, panelMetadata.Parent);
                Assert.Equal(44, items.Children.Count);
                items.LocalPosition = new float3(0f, 123f, 0f);
                scroll.ScrollTo(iteration + 1);
                Assert.Equal(123f, (float)items.LocalPosition.Y);
                root.AddComponent(menu);
            }
            menu.ScenePrepared(root);
            object lastPanel = Assert.Single(MenuContainers(menu, "PanelRuntimes").Cast<object>());
            menu.Dispose();
            menu.Dispose();
            root.RemoveComponent(menu);
            Assert.Empty((Array)lastPanel.GetType().GetProperty("Items").GetValue(lastPanel));
            Assert.Null(MenuField(menu, "PanelsById"));
            Assert.Null(MenuField(menu, "PanelRuntimes"));
            Assert.Null(MenuField(menu, "PanelHistory"));
            Assert.Same(panel, panelMetadata.Parent);
            Assert.Equal(44, items.Children.Count);
            items.Children[0].Components.OfType<RoundedRectComponent>().Single().Size = new int2(90, 30);
        }

        Entity NewEntity() {
            Entity entity = new Entity(CoreValue);
            entity.InitComponents();
            entity.InitChildren();
            return entity;
        }

        static object MenuField(MenuComponent menu, string name) {
            return typeof(MenuComponent).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(menu);
        }

        static System.Collections.IList MenuContainers(MenuComponent menu, string name) {
            return (System.Collections.IList)MenuField(menu, name);
        }

        /// <summary>Attaches the real scroll component before rows, matching runtime scene loading order.</summary>
        /// <param name="showScrollBar">Enables or disables the existing component-owned scrollbar.</param>
        /// <returns>Live item root whose runtime-only child is present before rows are loaded.</returns>
        Entity CreateItemsRoot(bool showScrollBar) {
            Entity root = new Entity(CoreValue);
            root.InitComponents();
            root.InitChildren();
            root.AddComponent(new ScrollComponent {
                Size = new int2(160, 210),
                ItemCount = 12,
                VisibleItemCount = 5,
                ShowScrollBar = showScrollBar
            });
            return root;
        }

        /// <summary>Adds an actual menu row carrying its existing marker and background dimensions.</summary>
        /// <param name="root">Root whose row children are being populated.</param>
        /// <param name="y">Prepared local Y coordinate of this row.</param>
        /// <param name="height">Prepared background height used by the legacy single-row fallback.</param>
        void AddRow(Entity root, float y, int height) {
            Entity row = new Entity(CoreValue);
            row.InitComponents();
            row.LocalPosition = new float3(0f, y, 0f);
            root.AddChild(row);
            row.AddComponent(new MenuItemComponent());
            row.AddComponent(new RoundedRectComponent { Size = new int2(160, height) });
        }

        /// <summary>Exercises the existing scroll translation boundary without changing its production visibility or initialization.</summary>
        /// <param name="root">Prepared menu item root.</param>
        /// <param name="offset">Requested offset measured in rows.</param>
        void ApplyOffset(Entity root, int offset) {
            MethodInfo method = typeof(MenuComponent).GetMethod("ApplyItemsScrollOffset", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method);
            method.Invoke(new MenuComponent(), new object[] { root, offset });
        }
    }
}
