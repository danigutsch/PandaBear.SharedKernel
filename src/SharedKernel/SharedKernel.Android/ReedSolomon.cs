namespace SharedKernel.Android;

/// <summary>Computes error correction codewords in the field of 256 elements with the polynomial x^8 + x^4 + x^3 + x^2 + 1.</summary>
internal static class ReedSolomon
{
    private const int Polynomial = 0x11D;

    /// <summary>Returns the remainder of the data after division by the generator with the roots 2^0 to 2^(length - 1).</summary>
    public static byte[] Correction(ReadOnlySpan<byte> data, int length)
    {
        var generator = Generator(length);
        var remainder = new byte[length];
        foreach (var value in data)
        {
            var factor = (byte)(value ^ remainder[0]);
            remainder.AsSpan(1).CopyTo(remainder);
            remainder[^1] = 0;
            for (var index = 0; index < length; index++)
            {
                remainder[index] ^= Multiply(generator[index], factor);
            }
        }

        return remainder;
    }

    /// <summary>Multiplies two elements of the field.</summary>
    public static byte Multiply(int left, int right)
    {
        var product = 0;
        for (var bit = 7; bit >= 0; bit--)
        {
            product = (product << 1) ^ ((product >> 7) * Polynomial);
            product ^= ((right >> bit) & 1) * left;
        }

        return (byte)product;
    }

    /// <summary>Returns the coefficients of the generator without the leading 1, from the highest power.</summary>
    private static byte[] Generator(int length)
    {
        var generator = new byte[length];
        generator[^1] = 1;
        byte root = 1;
        for (var degree = 0; degree < length; degree++)
        {
            for (var index = 0; index < length; index++)
            {
                generator[index] = Multiply(generator[index], root);
                if (index + 1 < length)
                {
                    generator[index] ^= generator[index + 1];
                }
            }

            root = Multiply(root, 2);
        }

        return generator;
    }
}
