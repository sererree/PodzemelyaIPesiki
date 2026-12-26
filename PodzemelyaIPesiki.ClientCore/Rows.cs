using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.ClientCore;

// Строки для списков на экране
public sealed record PlayerRow(string Name, string Email, string Hero, string Info, string Image, bool IsCurrent);
public sealed record HeroRow(HeroId Id, string Title, string Ability, string Image, string Status, bool IsMine);
public sealed record QuestRow(string Id, string Title, string Image);
public sealed record ChoiceRow(string Label, int Value);
public sealed record StepOption(string Label, ExitStep Step);
public sealed record ResultRow(string Title, string Details);

/// <summary>Что нарисовать в клетке поля.</summary>
public sealed record CellView(int X, int Y, string? Image, int Rotation, string? Paw, bool Disarmed,
    int Broken, bool Ghost, int RouteIndex);
