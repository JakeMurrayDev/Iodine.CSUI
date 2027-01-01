namespace Iodine.CSUI.Rendering;

/// <summary>
/// The squares a GPU keeps a texture in. Apple's compress each one by itself, and Metal now and then garbles one that two
/// small copies of the same submission write parts of, however they are ordered: the texels stay wrong until they are
/// written again. So a submission never writes to a block twice.
/// </summary>
internal static class TextureBlocks
{
    /// <summary>The side of a block, in texels.</summary>
    public const int Side = 16;

    /// <summary>Returns where the first block begins that holds nothing before a texel.</summary>
    /// <param name="texel">A column or a row.</param>
    /// <returns><paramref name="texel"/>, rounded up to a block's edge.</returns>
    public static int From(int texel) => (texel + Side - 1) / Side * Side;
}

/// <summary>One write to a texture, as tests see what a frame sent.</summary>
/// <param name="Texture">The texture's handle.</param>
/// <param name="Level">The mip level.</param>
/// <param name="Layer">The array layer.</param>
/// <param name="X">The left column written.</param>
/// <param name="Y">The top row written.</param>
/// <param name="W">The width, in texels.</param>
/// <param name="H">The height, in texels.</param>
internal readonly record struct TextureWrite(nint Texture, int Level, int Layer, int X, int Y, int W, int H);
