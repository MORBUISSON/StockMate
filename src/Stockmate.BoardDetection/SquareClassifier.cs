using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Stockmate.BoardDetection;

/// <summary>
/// Small neural network that names the piece on a 32 x 32 picture of one square. It was trained on synthetic boards drawn with
/// many piece sets, and runs here in plain C#: nothing to install, nothing sent anywhere.
/// </summary>
internal static class SquareClassifier
{
    public const int Side = 32;
    public const string Classes = ".PNBRQKpnbrqk";

    public const int Traits = 64;                 // size of the last layer before the answer

    private const int Width = 24;                 // channels of the first layer; the next two double it
    private static readonly Layer[] Layers = Load();

    private sealed record Layer(int Inputs, int Outputs, float[] Weights, float[] Bias);

    /// <param name="rgb">Row by row, three bytes per pixel.</param>
    /// <returns>
    /// One score per class, highest = most likely; and the description from which the network draws its answer, scaled to length one:
    /// two pictures of the same piece give nearly the same one, even when the network does not know which piece it is.
    /// </returns>
    public static (float[] Scores, float[] Traits) Look(ReadOnlySpan<byte> rgb)
    {
        var values = new float[Side * Side * 3];
        for (var i = 0; i < values.Length; i++) values[i] = rgb[i] / 255f - .5f;
        var side = Side;
        float[] traits = [];
        foreach (var layer in Layers.AsSpan(0, 3))
        {
            values = Pool(Convolve(values, side, layer), side, layer.Outputs);
            side /= 2;
        }
        foreach (var layer in Layers.AsSpan(3))
        {
            var next = (float[])layer.Bias.Clone();
            Accumulate(values, layer.Weights, next);
            if (layer != Layers[^1])
            {
                Rectify(next);
                var length = Math.Max(1e-6f, MathF.Sqrt(next.Sum(v => v * v)));
                traits = [.. next.Select(v => v / length)];
            }
            values = next;
        }
        return (values, traits);
    }

    private static float[] Convolve(float[] input, int side, Layer layer)
    {
        var output = new float[side * side * layer.Outputs];
        var row = layer.Inputs * layer.Outputs;   // weights of one kernel position
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var sums = output.AsSpan((y * side + x) * layer.Outputs, layer.Outputs);
                layer.Bias.CopyTo(sums);
                for (var ky = Math.Max(0, 1 - y); ky < Math.Min(3, side + 1 - y); ky++)
                    for (var kx = Math.Max(0, 1 - x); kx < Math.Min(3, side + 1 - x); kx++)
                        Accumulate(input.AsSpan(((y + ky - 1) * side + x + kx - 1) * layer.Inputs, layer.Inputs), layer.Weights.AsSpan((ky * 3 + kx) * row, row), sums);
                Rectify(sums);
            }
        return output;
    }

    // sums += input x weights, skipping the many inputs that the previous layer set to zero.
    private static void Accumulate(ReadOnlySpan<float> input, ReadOnlySpan<float> weights, Span<float> sums)
    {
        var lanes = MemoryMarshal.Cast<float, Vector<float>>(sums);
        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] == 0) continue;
            var line = weights.Slice(i * sums.Length, sums.Length);
            var wide = MemoryMarshal.Cast<float, Vector<float>>(line);
            var factor = new Vector<float>(input[i]);
            for (var j = 0; j < lanes.Length; j++) lanes[j] += factor * wide[j];
            for (var j = lanes.Length * Vector<float>.Count; j < sums.Length; j++) sums[j] += input[i] * line[j];
        }
    }

    private static void Rectify(Span<float> values)
    {
        foreach (ref var v in values) v = Math.Max(0, v);
    }

    private static float[] Pool(float[] input, int side, int channels)
    {
        var half = side / 2;
        var output = new float[half * half * channels];
        for (var y = 0; y < half; y++)
            for (var x = 0; x < half; x++)
                for (var c = 0; c < channels; c++)
                {
                    var i = (2 * y * side + 2 * x) * channels + c;
                    output[(y * half + x) * channels + c] = Math.Max(Math.Max(input[i], input[i + channels]), Math.Max(input[i + side * channels], input[i + (side + 1) * channels]));
                }
        return output;
    }

    // The file is written by tools/export_model.py: for each layer its weights [position][input][output], then its bias.
    private static Layer[] Load()
    {
        using var stream = typeof(SquareClassifier).Assembly.GetManifestResourceStream("pieces.bin")!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var numbers = MemoryMarshal.Cast<byte, float>(bytes);
        var layers = new List<Layer>();
        foreach (var (positions, inputs, outputs) in new[] { (9, 3, Width), (9, Width, 2 * Width), (9, 2 * Width, 4 * Width), (1, 4 * 4 * 4 * Width, Traits), (1, Traits, Classes.Length) })
        {
            var count = positions * inputs * outputs;
            layers.Add(new Layer(inputs, outputs, numbers[..count].ToArray(), numbers.Slice(count, outputs).ToArray()));
            numbers = numbers[(count + outputs)..];
        }
        return numbers.IsEmpty ? [.. layers] : throw new InvalidDataException("pieces.bin");
    }
}
