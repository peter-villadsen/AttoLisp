using System;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace AttoLisp.Tests
{
    public class ProgramTests
    {
        private static string RunScript(string source)
        {
            var script = Path.GetTempFileName();
            try
            {
                File.WriteAllText(script, source);
                var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true };
                info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "AttoLisp.dll"));
                info.ArgumentList.Add(script);
                using var process = Process.Start(info)!;
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                Assert.Equal(0, process.ExitCode);
                return output;
            }
            finally
            {
                File.Delete(script);
            }
        }

        [Fact]
        public void RuntimeError_IsNotReportedAsSyntaxError()
        {
            var output = RunScript("(undefined-function 1)");
            Assert.Contains("Error while running", output);
            Assert.Contains("Undefined symbol: undefined-function", output);
            Assert.DoesNotContain("Syntax error", output);
        }

        [Fact]
        public void ParseError_IsReportedAsSyntaxErrorWithLocation()
        {
            var output = RunScript("(print 1");
            Assert.Contains("Syntax error while reading", output);
            Assert.Contains("Location: (line 1", output);
        }

        [Fact]
        public void DeepNonTailRecursion_Works()
        {
            var output = RunScript("(define f (n) (if (= n 0) 0 (+ 1 (f (- n 1))))) (print (f 20000))");
            Assert.Contains("20000", output);
        }
    }
}
