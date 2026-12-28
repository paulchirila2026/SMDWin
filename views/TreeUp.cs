using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SMDWin.Views
{
    /// <summary>
    /// One step up from an element, whatever it is. A click on a text can come from a piece of that text (Run), which is not a drawn element:
    /// VisualTreeHelper.GetParent stops with "Run is not a Visual or Visual3D" for it.
    /// </summary>
    internal static class TreeUp
    {
        internal static DependencyObject? Parent(DependencyObject? d) => d switch
        {
            null => null,
            Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(d),
            FrameworkContentElement f => f.Parent ?? ContentOperations.GetParent(f),
            ContentElement c => ContentOperations.GetParent(c),
            _ => LogicalTreeHelper.GetParent(d),
        };

        /// <summary>
        /// The pieces of a text; empty for a plain one. Reading TextBlock.Inlines just to count them turns a plain text into one made of pieces, for
        /// good: after a self-test had looked at all the texts, every click on a menu name came from a Run.
        /// </summary>
        internal static List<Inline> Pieces(TextBlock tb) => LogicalTreeHelper.GetChildren(tb).OfType<Inline>().ToList();
    }
}
