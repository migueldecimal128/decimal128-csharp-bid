// SPDX-FileCopyrightText: 2026 MiguelDecimal128
// SPDX-License-Identifier: MIT

using System.IO;
using Xunit;

namespace Decimal128.Tests;

public class ResourceLoadTests
{
    [Fact]
    public void loadDqAdd()
    {
        string path = Path.Combine(Rosetta.ResourcesPath, "dectest", "dqAdd.decTest");
        Assert.True(File.Exists(path), "dqAdd.decTest not found");
        string text = File.ReadAllText(path);
        Assert.False(text.Length == 0);
        Assert.Contains("dqadd", text);
    }
}
