using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace TorettoLauncher.ViewModels;

public sealed class TutorialStepViewModel
{
    private readonly Lazy<Bitmap> _image;

    public TutorialStepViewModel(
        int index,
        string railTitle,
        string railHint,
        string eyebrow,
        string title,
        string description,
        IReadOnlyList<string> bullets,
        string tip,
        string actionLabel,
        string actionTarget,
        string imageUri)
    {
        Index = index;
        RailTitle = railTitle;
        RailHint = railHint;
        Eyebrow = eyebrow;
        Title = title;
        Description = description;
        Bullets = bullets.Select(text => new TutorialBullet(text)).ToArray();
        Tip = tip;
        ActionLabel = actionLabel;
        ActionTarget = actionTarget;
        _image = new Lazy<Bitmap>(() => LoadBitmap(imageUri), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public int Index { get; }

    public string Number => $"{Index + 1:00}";

    public string RailTitle { get; }

    public string RailHint { get; }

    public string Eyebrow { get; }

    public string Title { get; }

    public string Description { get; }

    public IReadOnlyList<TutorialBullet> Bullets { get; }

    public string Tip { get; }

    public string ActionLabel { get; }

    public string ActionTarget { get; }

    public Bitmap Image => _image.Value;

    public override string ToString() => $"{Number} · {RailTitle}";

    private static Bitmap LoadBitmap(string imageUri)
    {
        using var stream = AssetLoader.Open(new Uri(imageUri));
        return new Bitmap(stream);
    }
}
