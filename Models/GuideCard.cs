namespace TorettoLauncher.Models;

public sealed record GuideCard(
    string Step,
    string Icon,
    string Title,
    string Description,
    string ActionText,
    string Target);

public sealed record InfoCard(
    string Icon,
    string Title,
    string Badge,
    string Description);
