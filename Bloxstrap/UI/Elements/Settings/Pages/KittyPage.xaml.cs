namespace Bloxstrap.UI.Elements.Settings.Pages
{
    public partial class KittyPage
    {
        public KittyPage()
        {
            InitializeComponent();
            OverlayToggle.IsChecked = Kitty.KittyOverlay.Enabled;
            OverlayToggle.Checked += (_, _) => Kitty.KittyOverlay.SetEnabled(true);
            OverlayToggle.Unchecked += (_, _) => Kitty.KittyOverlay.SetEnabled(false);
        }
    }
}
