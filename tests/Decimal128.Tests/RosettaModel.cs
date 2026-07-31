using System.Collections.Generic;

namespace Decimal128.Tests;

public enum Source
{
    Dectest,
    Fptest,
    Intel,
    Native
}

public class RosettaCase
{
    public Source Src { get; set; }
    public string Text { get; set; } = "";
    public string Operation { get; set; } = "";
    public List<string> Operands { get; set; } = new();
    public string Result { get; set; } = "";
    public string ExpectedFlags { get; set; } = ""; // canonical xuozi
    public string Rounding { get; set; } = ""; // canonical rounding token
    public string Traps { get; set; } = "";
}

public enum Outcome
{
    Pass,
    Fail,
    Unsupported
}

public class RosettaResult
{
    public int Total { get; set; }
    public int Passed { get; set; }
    public int Failed { get; set; }
    public int Unsupported { get; set; }
    public List<string> Failures { get; set; } = new();
}
