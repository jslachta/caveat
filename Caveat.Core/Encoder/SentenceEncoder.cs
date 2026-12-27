using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Caveat.Core;

/// <summary>
/// The neural network: token ids of one sentence → one vector (a list of 384 numbers) that stands for its meaning.
/// Sentences with a similar meaning get similar vectors. See docs/jak-to-funguje.md.
/// </summary>
public sealed class SentenceEncoder : IDisposable
{
    private readonly InferenceSession _session;
    private readonly HeadsEncoder _settings;

    public SentenceEncoder(string onnxPath, HeadsEncoder settings, int threads)
    {
        if (settings.Pooling != "mean")
        {
            throw new NotSupportedException($"Pooling '{settings.Pooling}' is not implemented, only 'mean' is.");
        }

        _settings = settings;
        using var options = new SessionOptions { IntraOpNumThreads = threads, InterOpNumThreads = 1 };
        _session = new InferenceSession(onnxPath, options);
    }

    public float[] Encode(long[] tokenIds)
    {
        var shape = new[] { 1, tokenIds.Length };
        // The mask marks real tokens as opposed to padding. A single sentence has no padding: all ones.
        var mask = new long[tokenIds.Length];
        Array.Fill(mask, 1L);

        using var results = _session.Run(
        [
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(tokenIds, shape)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(mask, shape)),
        ]);
        var tokenVectors = results[0].AsTensor<float>(); // 1 x tokens x dimension

        // Pooling: the network returns a vector per token, the heads need one per sentence. Their average is used,
        // because the heads were trained on averages.
        var vector = new float[tokenVectors.Dimensions[2]];
        for (var token = 0; token < tokenIds.Length; token++)
        {
            for (var d = 0; d < vector.Length; d++)
            {
                vector[d] += tokenVectors[0, token, d];
            }
        }

        for (var d = 0; d < vector.Length; d++)
        {
            vector[d] /= tokenIds.Length;
        }

        if (_settings.Normalize)
        {
            // Some encoders are meant to be used with vectors scaled to length one.
            var length = MathF.Sqrt(vector.Sum(v => v * v));
            for (var d = 0; d < vector.Length; d++)
            {
                vector[d] /= length;
            }
        }

        return vector;
    }

    public void Dispose() => _session.Dispose();
}
