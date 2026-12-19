using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage("Usage", "xUnit1031:Do not use blocking task operations in test method",
    Justification = "The test measures whether calls made on a capped thread pool return, so it has to wait for them from outside; both waits have a timeout.",
    Scope = "member",
    Target = "~M:Masterly.Specification.UnitTests.BreakItP3LogicP2FixesTests.IsSatisfiedBy_Should_Complete_When_Every_Pool_Thread_Evaluates_A_Long_Chain")]

[assembly: SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken",
    Justification = "The wait for the workers to start is bounded by its own timeout.",
    Scope = "member",
    Target = "~M:Masterly.Specification.UnitTests.BreakItP3LogicP2FixesTests.IsSatisfiedBy_Should_Complete_When_Every_Pool_Thread_Evaluates_A_Long_Chain")]
