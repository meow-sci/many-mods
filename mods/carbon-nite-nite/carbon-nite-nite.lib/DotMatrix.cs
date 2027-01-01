using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;

[assembly: InternalsVisibleTo("CarbonNiteNite.HostChecks")]

namespace OutOfOptions.CarbonNiteNite;

// One dark border row above and below seven active rows. Store only lit cells.
internal sealed class DotMatrix
{
    internal const int Width = 64, Capacity = Width * 7;
    private const float Pitch = .0092f;
    private readonly record struct Cell(byte Column, byte Row);
    private readonly Cell[] cells = new Cell[Capacity];
    private string? label;
    private int offset;
    private double epoch;
    internal int Count { get; private set; }

    internal bool Layout(string text, double now)
    {
        bool changed = label != text;
        if (changed) epoch = now;
        bool hearts = text == Readout.Hearts;
        int columns = hearts ? 7 : 5;
        int stride = hearts ? 14 : 6;
        int width = (text.Length - 1) * stride + columns;
        int x = (Width - width) / 2;
        if (width > Width)
        {
            // Pause on each end, then wrap back to the start of the name.
            int overflow = width - Width;
            x = -Math.Clamp((int)((now - epoch) * 10 % (overflow + 24)) - 12, 0, overflow);
        }
        if (!changed && offset == x) return false;
        label = text;
        offset = x;
        Count = 0;
        for (int i = Math.Max(0, -x / stride); i < text.Length && x + i * stride < Width; i++)
        {
            ulong glyph = hearts ? 0x0e1f3f7e3f1f0eUL : Glyph(text[i]);
            for (int j = 0; j < columns; j++, glyph >>= 8)
            {
                int column = x + i * stride + j;
                if ((uint)column >= Width) continue;
                for (uint bits = (byte)glyph; bits != 0; bits &= bits - 1)
                    cells[Count++] = new((byte)column, (byte)System.Numerics.BitOperations.TrailingZeroCount(bits));
            }
        }
        return true;
    }

    // Each byte is one column, starting at the low byte. Bit zero is the top.
    private static ulong Glyph(char letter) => char.ToUpperInvariant(letter) switch
    {
        'A' => 0x7e1111117e, 'B' => 0x364949497f, 'C' => 0x224141413e, 'D' => 0x1c2241417f,
        'E' => 0x414949497f, 'F' => 0x010909097f, 'G' => 0x7a4949413e, 'H' => 0x7f0808087f,
        'I' => 0x00417f4100, 'J' => 0x013f414020, 'K' => 0x412214087f, 'L' => 0x404040407f,
        'M' => 0x7f020c027f, 'N' => 0x7f1008047f, 'O' => 0x3e4141413e, 'P' => 0x060909097f,
        'Q' => 0x5e2151413e, 'R' => 0x462919097f, 'S' => 0x3249494926, 'T' => 0x01017f0101,
        'U' => 0x3f4040403f, 'V' => 0x1f2040201f, 'W' => 0x3f4038403f, 'X' => 0x6314081463,
        'Y' => 0x0304780403, 'Z' => 0x4345495161,
        '0' => 0x3e4549513e, '1' => 0x00407f4200, '2' => 0x4649516142, '3' => 0x3649494122,
        '4' => 0x107f121418, '5' => 0x3945454527, '6' => 0x3049494a3c, '7' => 0x0305091161,
        '8' => 0x3649494936, '9' => 0x1e29494906, '°' => 0x0002050200, '-' => 0x0808080808,
        '.' => 0x0060600000, '\'' => 0x0000030000, '_' => 0x4040404040, ' ' => 0,
        _ => 0x0609510102
    };

    internal void Write(Span<PartModel.PerInstanceData> output, in double4x4 matrix, double3 center, Readout readout)
    {
        var packed = float4x4.Pack(in matrix);
        var up = new float3(packed.M11, packed.M12, packed.M13) * Pitch;
        var right = new float3(packed.M21, packed.M22, packed.M23) * Pitch;
        var start = new float3((float)center.X, (float)center.Y, (float)center.Z) + up * 3 - right * 31.5f;
        // MeshIndirect's status-light bit selects the instance's RGB emissive override.
        var dot = new PartModel.PerInstanceData { ModelMatrix = packed, StateBitFlag = 1 << 7 };
        for (int i = 0; i < Count; i++)
        {
            var cell = cells[i];
            dot.ModelMatrix.Translation = start + right * cell.Column - up * cell.Row;
            dot.EmissiveColor = Math.Abs(readout.Scan - cell.Column) <= 2 ? 0xffffff : readout.Color;
            output[i] = dot;
        }
    }
}
