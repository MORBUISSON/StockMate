namespace Stockmate.BoardDetection;

/// <summary>A picture in 32-bit BGRA, rows from top to bottom without padding.</summary>
public sealed record Frame(int Width, int Height, byte[] Pixels);
