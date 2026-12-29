// Le même style pour tout ce qui s'ouvre : fenêtre, menus, bulles d'aide et messages.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace Vitrail
{
    static class Apparence
    {
        public static bool Sombre
        {
            get { return 0.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)); }
        }

        public static object Lire(string xaml)
        {
            using (var x = Assembly.GetExecutingAssembly().GetManifestResourceStream(xaml)) return XamlReader.Load(x);
        }

        // Clair, sombre
        static readonly Dictionary<string, string[]> Couleurs = new Dictionary<string, string[]> {
            { "Fond", new[] { "#F5F5F7", "#1E1E1E" } },
            { "Carte", new[] { "#FFFFFF", "#2C2C2E" } },
            { "Bord", new[] { "#D9D9DE", "#48484A" } },
            { "Discret", new[] { "#E3E3E8", "#48484A" } },
            { "Rail", new[] { "#8E8E93", "#7C7C80" } },
            { "Texte", new[] { "#1D1D1F", "#F5F5F7" } },
            { "Second", new[] { "#636366", "#AEAEB2" } },
            { "Leve", new[] { "#FFFFFF", "#6C6C70" } },
            { "Accent", new[] { "#0071E3", "#0071E3" } },
            { "Danger", new[] { "#D70015", "#D70015" } },
            { "LienTexte", new[] { "#0066CC", "#4DA3FF" } } };

        public static System.Drawing.Color Teinte(string nom) { return System.Drawing.ColorTranslator.FromHtml(Couleurs[nom][Sombre ? 1 : 0]); }

        // Relu à chaque ouverture : suit le thème clair ou sombre de Windows.
        public static ResourceDictionary Charger()
        {
            var r = (ResourceDictionary)Lire("Style.xaml");
            int theme = Sombre ? 1 : 0;
            foreach (var c in Couleurs) r[c.Key] = new BrushConverter().ConvertFromString(c.Value[theme]);
            return r;
        }

        /// Un message. Sans « annuler », un seul bouton.
        public static bool Demander(string titre, string texte, string action, bool annuler)
        {
            var f = (Window)Lire("Message.xaml");
            f.Resources.MergedDictionaries.Add(Charger());
            ((TextBlock)f.FindName("Titre")).Text = titre;
            ((TextBlock)f.FindName("Texte")).Text = texte;
            var oui = (Button)f.FindName("Oui");
            var non = (Button)f.FindName("Non");
            oui.Content = action;
            oui.SetResourceReference(Control.BackgroundProperty, annuler ? "Danger" : "Accent");
            oui.Click += delegate { f.DialogResult = true; };
            if (!annuler) { non.Visibility = Visibility.Collapsed; oui.IsCancel = true; oui.Margin = new Thickness(0); }
            f.MouseLeftButtonDown += delegate { f.DragMove(); };
            f.Loaded += delegate { f.Activate(); (annuler ? non : oui).Focus(); };
            return f.ShowDialog() == true;
        }
    }
}
