using System.Diagnostics.CodeAnalysis;

[assembly: SuppressMessage("Usage", "xUnit1031:Do not use blocking task operations in test method",
    Justification = "The child process has already exited when its output tasks are read.",
    Scope = "member",
    Target = "~M:Masterly.Specification.UnitTests.BreakItP2StackProbe.BI2_3_A_Long_Flat_Filter_Should_Be_Accepted_Or_Rejected_Not_Kill_The_Process(System.String,System.Int32)")]
