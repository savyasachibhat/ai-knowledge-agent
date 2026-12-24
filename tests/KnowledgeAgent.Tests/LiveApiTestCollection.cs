using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Every test that hits the real Voyage AI API shares this collection so xunit runs them
/// sequentially instead of in parallel (its default per-class behavior). Without this, running
/// `dotnet test` fires DocumentSearchServiceTests, RagAnswerServiceTests, and AgentServiceTests
/// at the same time - each needs 2+ Voyage requests (seed + search), so concurrently that
/// blows past Voyage's 3-RPM-without-a-card-on-file limit even though every test passes
/// individually. Found by actually running the full suite, not assumed.
/// </summary>
[CollectionDefinition("Live API tests", DisableParallelization = true)]
public class LiveApiTestCollection : ICollectionFixture<LiveApiFixture>;
