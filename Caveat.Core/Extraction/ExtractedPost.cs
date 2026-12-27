namespace Caveat.Core;

public enum BlockKind { Author, Meta, Body, Quoted, Other }

/// <summary>Rectangle in pixels of the source image.</summary>
public readonly record struct BoundingBox(float X, float Y, float Width, float Height);

/// <summary>A word read by OCR. <see cref="Start"/> and <see cref="Length"/> point into <see cref="PostBlock.Text"/>.</summary>
public sealed record OcrWord(string Text, int Start, int Length, float Confidence, BoundingBox Bounds);

public sealed record PostBlock(BlockKind Kind, string Text, IReadOnlyList<OcrWord> Words);

/// <summary><see cref="Language"/> is the language code of the post ("cs", "en"), independent of the UI language.</summary>
public sealed record ExtractedPost(string Language, IReadOnlyList<PostBlock> Blocks);
