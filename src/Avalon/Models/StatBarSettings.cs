using System.ComponentModel;
using System.Text.Json.Serialization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Mosaic.UI.Wpf.Json;

namespace Avalon.Models
{
    /// <summary>
    /// Appearance of the stat bar shown above the command input.
    /// </summary>
    public partial class StatBarSettings : ObservableObject
    {
        /// <summary>
        /// Gets or sets the font used by the stat bar's shields.
        /// </summary>
        [property: Category("Stat Bar")]
        [property: DisplayName("Font")]
        [property: Description("The font used by the shields on the stat bar.")]
        [property: JsonConverter(typeof(FontFamilySerializer))]
        [ObservableProperty]
        public partial FontFamily Font { get; set; } = new("Segoe UI");

        /// <summary>
        /// Gets or sets the font size used by the stat bar's shields.
        /// </summary>
        [property: Category("Stat Bar")]
        [property: DisplayName("Font Size")]
        [property: Description("The font size used by the shields on the stat bar (6 to 48).")]
        [ObservableProperty]
        public partial double FontSize { get; set; } = 12.0;

        partial void OnFontSizeChanged(double value)
        {
            var clamped = double.IsNaN(value) ? 12.0 : Math.Clamp(value, 6.0, 48.0);
            if (clamped != value)
            {
                FontSize = clamped;
            }
        }

        /// <summary>
        /// The summary shown for this object in a property grid.
        /// </summary>
        public override string ToString() => $"{Font?.Source ?? "Default"}, {FontSize:0.#}pt";
    }
}
