namespace InboxHero.Shared.Tests.AI;

public sealed class DeterministicEmbeddingHelperTests
{
    [Fact]
    public void ComputeCosineSimilarity_IdenticalNormalizedVectors_ReturnsOne()
    {
        var vec = DeterministicEmbeddingHelper.GenerateDeterministicVector("autumn launch pricing");

        var similarity = DeterministicEmbeddingHelper.ComputeCosineSimilarity(vec, vec);

        similarity.Should().BeApproximately(1.0, 1e-6);
    }

    [Fact]
    public void ComputeCosineSimilarity_OrthogonalVectors_ReturnsZero()
    {
        ReadOnlySpan<float> a = [1f, 0f, 0f];
        ReadOnlySpan<float> b = [0f, 1f, 0f];

        var similarity = DeterministicEmbeddingHelper.ComputeCosineSimilarity(a, b);

        similarity.Should().Be(0.0);
    }

    [Fact]
    public void ComputeCosineSimilarity_ZeroNormOrEmptyVector_ReturnsZero()
    {
        ReadOnlySpan<float> zero = [0f, 0f];
        ReadOnlySpan<float> nonZero = [1f, 2f];

        DeterministicEmbeddingHelper.ComputeCosineSimilarity(zero, nonZero).Should().Be(0.0);
        DeterministicEmbeddingHelper.ComputeCosineSimilarity([], nonZero).Should().Be(0.0);
    }
}
