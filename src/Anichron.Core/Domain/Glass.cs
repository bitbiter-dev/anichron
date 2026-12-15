namespace Anichron.Core.Domain;

public sealed record Glass(int Blur, decimal Opacity)
{
    public const int MinBlur = 0;
    public const int MaxBlur = 24;
    public const int BlurStep = 1;
    public const decimal MinOpacity = 0.20m;
    public const decimal MaxOpacity = 0.95m;
    public const decimal OpacityStep = 0.05m;

    public static bool Accepts(int blur, decimal opacity)
        => blur is >= MinBlur and <= MaxBlur
            && blur % BlurStep == 0
            && opacity is >= MinOpacity and <= MaxOpacity
            && opacity % OpacityStep == 0;
}
