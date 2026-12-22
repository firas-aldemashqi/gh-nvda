using System.Windows;
using GhNvda.Contracts.Localization;

namespace GhNvda.App.Shell;

/// <summary>
/// The single window. Direction is right-to-left for the whole window, not per element, so every child
/// inherits it and mixed Latin text inside Arabic sentences still lays out correctly.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Creates the window with its Arabic title from the catalog.</summary>
    public MainWindow()
    {
        InitializeComponent();
        Title = Ar.App.WindowTitle;
    }
}
