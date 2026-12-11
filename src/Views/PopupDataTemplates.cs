using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.VisualTree;
using System.Runtime.CompilerServices;

namespace SourceGit.Views
{
    public class PopupDataTemplates : IDataTemplate
    {
        private static readonly ConditionalWeakTable<object, Control> ViewCache = new();

        public bool Match(object data)
        {
            return data is ViewModels.Popup;
        }

        public Control Build(object param)
        {
            if (ViewCache.TryGetValue(param, out var cached))
                return cached;

            var control = ControlExtensions.CreateFromViewModels(param);
            if (control == null)
                return null;

            ViewCache.Add(param, control);

            control.Loaded += (o, e) =>
            {
                if (o is not Control ctl)
                    return;

                var inputs = ctl.GetVisualDescendants();
                foreach (var input in inputs)
                {
                    if (input is SelectableTextBlock)
                        continue;

                    if (input is InputElement { Focusable: true, IsEffectivelyEnabled: true } focusable)
                    {
                        focusable.Focus(NavigationMethod.Directional);
                        if (input is TextBox box)
                            box.CaretIndex = box.CaretIndex = box.Text?.Length ?? 0;
                        return;
                    }
                }

                // Although this control may not be focusable, we only want to change the window's previous focus after the call.
                ctl.Focus(NavigationMethod.Directional);
            };

            return control;
        }
    }
}
