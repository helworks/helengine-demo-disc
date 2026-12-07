namespace DemoDisc.menu {
    /// <summary>
    /// Stores the live scene references associated with one baked city menu panel.
    /// </summary>
    internal sealed class MenuPanelRuntime : IDisposable {
        /// <summary>Owns the wrapper array and its item records; item scene references remain borrowed.</summary>
        [NativeOwnedMember]
        MenuItemRuntime[] ItemsValue;

        /// <summary>
        /// Initializes one baked city menu panel runtime record.
        /// </summary>
        /// <param name="definition">Serialized panel metadata component.</param>
        /// <param name="rootEntity">Root entity that owns the panel subtree.</param>
        /// <param name="itemsRootEntity">Scrolling item-root entity translated as the row offset changes.</param>
        /// <param name="itemsScrollComponent">Reusable row-based scroll component bound to the panel item list.</param>
        /// <param name="items">Enabled baked menu items contained by the panel.</param>
        public MenuPanelRuntime(
            MenuPanelComponent definition,
            Entity rootEntity,
            Entity itemsRootEntity,
            ScrollComponent itemsScrollComponent,
            [NativeTakesOwnership] MenuItemRuntime[] items) {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            RootEntity = rootEntity ?? throw new ArgumentNullException(nameof(rootEntity));
            ItemsRootEntity = itemsRootEntity ?? throw new ArgumentNullException(nameof(itemsRootEntity));
            ItemsScrollComponent = itemsScrollComponent ?? throw new ArgumentNullException(nameof(itemsScrollComponent));
            ItemsValue = items ?? throw new ArgumentNullException(nameof(items));
            SelectedItemIndex = -1;
        }

        /// <summary>
        /// Gets the serialized panel metadata component.
        /// </summary>
        public MenuPanelComponent Definition { get; }

        /// <summary>
        /// Gets the root entity that owns the baked panel subtree.
        /// </summary>
        public Entity RootEntity { get; }

        /// <summary>
        /// Gets the scrolling item-root entity translated when the scroll offset changes.
        /// </summary>
        public Entity ItemsRootEntity { get; }

        /// <summary>
        /// Gets the reusable row-based scroll component bound to the panel item list.
        /// </summary>
        public ScrollComponent ItemsScrollComponent { get; }

        /// <summary>
        /// Gets the enabled baked menu items contained by the panel.
        /// </summary>
        public MenuItemRuntime[] Items => ItemsValue ?? Array.Empty<MenuItemRuntime>();

        /// <summary>Deletes only owned wrapper records and their array; borrowed scene entities/components stay alive.</summary>
        public void Dispose() {
            NativeOwnership.DeleteItemsAndRelease(ref ItemsValue);
            SelectedItemIndex = -1;
        }

        /// <summary>
        /// Gets or sets the currently selected enabled-item index.
        /// </summary>
        public int SelectedItemIndex { get; set; }
    }
}
