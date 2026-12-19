using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage("Usage", "xUnit1031:Do not use blocking task operations in test method",
    Justification = "The test measures whether the evaluation finishes in time, so it has to wait for it from outside with a timeout.",
    Scope = "member",
    Target = "~M:Masterly.Specification.UnitTests.BreakItP5XorChainTests.Xor_Chain_Of_30_Should_Evaluate_Within_Seconds")]
