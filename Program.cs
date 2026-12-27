// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
namespace SVXPlayer;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--self-test")) return SelfTest.Run();
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
