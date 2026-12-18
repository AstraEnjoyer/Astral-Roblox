using System.ComponentModel;
using Astral.Core;
using Astral.Desktop.Services;
using Astral.Desktop.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace Astral.Desktop.Views;

public partial class ToolPage : UserControl
{
    private MainViewModel Model => (MainViewModel)DataContext!;
    private IStorageProvider Storage => TopLevel.GetTopLevel(this)!.StorageProvider;
    private Image? _pointer, _shift;
    public ToolPage()
    {
        InitializeComponent();
        DetachedFromVisualTree += (_, _) => ClearPreview();
    }

    // Keep only the active page alive. In particular, numeric editors have a nontrivial layout cost.
    public void Show(Section page)
    {
        ClearPreview();
        var key = page is Section.GlobalSettings or Section.FastFlags ? "Editor" : page.ToString();
        Host.Content = null;
        IsVisible = Resources.TryGetValue(key, out var value) && value is IDataTemplate;
        if (IsVisible) Host.Content = ((IDataTemplate)value!).Build(DataContext);
    }

    private void ClearPreview()
    {
        if (_pointer != null && DataContext is MainViewModel model) model.PropertyChanged -= OnEdited;
        (_pointer?.Source as Bitmap)?.Dispose();
        (_shift?.Source as Bitmap)?.Dispose();
        _pointer = _shift = null;
    }

    private void PreviewLoaded(object? sender, RoutedEventArgs e)
    {
        ClearPreview();
        var images = ((Grid)sender!).Children.OfType<Image>().ToArray();
        _pointer = images[0];
        _shift = images[1];
        Model.PropertyChanged += OnEdited;
        RenderPreview();
    }

    private void OnEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Model.ColourA) or nameof(Model.ColourB) or nameof(Model.Pointer) or nameof(Model.Shift))
            RenderPreview();
    }

    private void RenderPreview()
    {
        if (_pointer == null || _shift == null) return;
        try { Draw(_pointer, Model.Pointer); Draw(_shift, Model.Shift); }
        catch (InvalidDataException) { /* Incomplete hex colour. Keep the last valid preview. */ }
        void Draw(Image image, int shape)
        {
            using var data = new MemoryStream(CursorArt.Render(shape, Model.ColourA, Model.ColourB));
            image.RenderTransform = shape == 0 ? new TranslateTransform(-14, -21) : null;
            var previous = image.Source;
            image.Source = new Bitmap(data);
            (previous as Bitmap)?.Dispose();
        }
    }

    private void SolidColour(object? sender, RoutedEventArgs e) => Model.ColourB = Model.ColourA;
    private void SearchKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Model.FindGamesCommand.Execute(null);
    }

    private async Task Pick(string title, string[] patterns, Func<string[], Task> use, bool many = false)
    {
        try
        {
            var selected = await Storage.OpenFilePickerAsync(new()
            {
                Title = title, AllowMultiple = many, FileTypeFilter = [new(title) { Patterns = patterns }]
            });
            var paths = selected.Select(f => f.TryGetLocalPath()).OfType<string>().ToArray();
            if (paths.Length > 0) await use(paths);
        }
        catch (Exception ex) { Model.Notice = ex.Message; }
    }

    private async Task Save(string name, Func<string, Task> use)
    {
        try
        {
            var file = await Storage.SaveFilePickerAsync(new()
            {
                SuggestedFileName = name, DefaultExtension = Path.GetExtension(name).TrimStart('.'),
                ShowOverwritePrompt = true
            });
            if (file?.TryGetLocalPath() is { } path) await use(path);
        }
        catch (Exception ex) { Model.Notice = ex.Message; }
    }

    private async void CleanImport(object? sender, RoutedEventArgs e) =>
        await Pick("Import allowed flags only", ["*.json"], paths => Model.CleanImport(paths[0]));

    private void RenamePack(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: PackRow row }) row.Rename();
    }

    private void RenameKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) RenamePack(sender, e);
    }

    private async void ImportOptions(object? sender, RoutedEventArgs e)
    {
        var flags = Model.EditingFlags;
        await Pick("Import settings", flags ? ["*.json"] : ["*.json", "*.xml"], paths => Model.OptionsFile(paths[0], false, flags));
    }

    private async void ExportOptions(object? sender, RoutedEventArgs e)
    {
        var flags = Model.EditingFlags;
        await Save(flags ? "ClientAppSettings.json" : "Astral-global.json", path => Model.OptionsFile(path, true, flags));
    }

    private async void Backup(object? sender, RoutedEventArgs e) => await Save("Astral-preferences.json", path => Model.BackupFile(path, false));
    private async void RestoreBackup(object? sender, RoutedEventArgs e) =>
        await Pick("Load Astral backup", ["*.json"], paths => Model.BackupFile(paths[0], true));

    private async void PickAsset(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key })
            await Pick("Choose asset", ["*" + Path.GetExtension(key)], paths => Model.ImportAssets(paths, key));
    }

    private async void ImportPacks(object? sender, RoutedEventArgs e) =>
        await Pick("Choose mod packs", ["*.zip"], paths => Model.ImportAssets(paths, null), true);

    private async void ImportFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            var result = await Storage.OpenFolderPickerAsync(new() { Title = "Choose your mod folder" });
            if (result.FirstOrDefault()?.TryGetLocalPath() is { } path) await Model.ImportAssets([path], null);
        }
        catch (Exception ex) { Model.Notice = ex.Message; }
    }

    private async void ExportPack(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PackRow row }) await Save("Astral-pack.zip", path => Model.ExportPack(row.Pack, path));
    }

    private async void SaveShortcut(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PlaceRow row })
            await Save($"Roblox-{row.Place.Place}.url", path => Model.ToolAction(() => Task.Run(() =>
                OnlineTools.SaveShortcut(row.Place.Place, path)), "Shortcut saved."));
    }

    private void LoadFonts(object? sender, RoutedEventArgs e)
    {
        var combo = (ComboBox)sender!;
        string[] fonts = ["Inter (default)", ..FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order()];
        combo.ItemsSource = fonts;
        combo.SelectedIndex = Math.Max(0, Array.IndexOf(fonts, Model.Tools.Font));
        combo.SelectionChanged += (_, _) =>
        {
            var t = Model.Tools;
            if (combo.SelectedIndex >= 0) Model.SetStyle(combo.SelectedIndex == 0 ? "" : fonts[combo.SelectedIndex],
                t.Shade, t.UseWallpaper, t.Gradient, false);
        };
    }

    private void LoadShade(object? sender, RoutedEventArgs e)
    {
        var shade = (NumericUpDown)sender!;
        shade.Value = Model.Tools.Shade;
        shade.ValueChanged += (_, _) =>
        {
            var t = Model.Tools;
            if (shade.Value is { } value) Model.SetStyle(t.Font, (int)value, t.UseWallpaper, t.Gradient, false);
        };
    }

    private void SetBackground(object? sender, RoutedEventArgs e)
    {
        var tag = ((Button)sender!).Tag as string;
        Model.SetStyle(Model.Tools.Font, Model.Tools.Shade, false, tag == "gradient");
        Model.Artwork = tag != "plain";
    }

    private async void ChooseWallpaper(object? sender, RoutedEventArgs e) =>
        await Pick("Choose wallpaper", ["*.jpg", "*.jpeg", "*.png"], paths => Model.ToolAction(async () =>
        {
            var wallpaper = Model.Wallpaper;
            await Task.Run(() =>
            {
                using var bytes = new MemoryStream(AssetLibrary.ReadAsset(paths[0]));
                using var codec = SkiaSharp.SKCodec.Create(bytes);
                if (codec == null || codec.Info.Width * (long)codec.Info.Height > 24_000_000)
                    throw new InvalidDataException("Choose a PNG or JPEG up to 24 megapixels.");
                using var bitmap = SkiaSharp.SKBitmap.Decode(codec) ?? throw new InvalidDataException("Invalid wallpaper.");
                using var png = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 95);
                Directory.CreateDirectory(Path.GetDirectoryName(wallpaper)!);
                File.WriteAllBytes(wallpaper, png.ToArray());
            });
            Model.SetStyle(Model.Tools.Font, Model.Tools.Shade, true, false);
        }));
}
