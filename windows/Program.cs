using System;
using System.Threading;
using System.Windows;

namespace Ribbit;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);
        using var single = new Mutex(true, "Ribbit-single-instance", out var first);
        if (!first) return 0;
        new App().Run();
        return 0;
    }
}
