namespace AttoLisp
{
    internal class Program
    {
        // Lisp recursion that is not a tail call uses C# stack, and the default 1 MB
        // allows only a little over 1,000 levels.
        private const int StackSize = 64 * 1024 * 1024;

        static void Main(string[] args)
        {
            var thread = new Thread(() => Run(args), StackSize);
            thread.Start();
            thread.Join();
        }

        private static void Run(string[] args)
        {
            // Parse command line switches and positional script files
            bool traceEval = false;
            bool traceParse = false;
            bool enterRepl = false;
            var scriptPaths = new List<string>();

            if (args != null)
            {
                foreach (var arg in args)
                {
                    var argLower = arg.ToLowerInvariant();
                    switch (argLower)
                    {
                        case "--trace":
                        case "-t":
                            traceEval = true;
                            break;
                        case "--traceparse":
                        case "-tp":
                            traceParse = true;
                            break;
                        case "--repl":
                        case "-r":
                            enterRepl = true;
                            break;
                        default:
                            // treat anything else as a script path
                            scriptPaths.Add(arg);
                            break;
                    }
                }
            }

            // If no scripts and no --repl flag, default to REPL mode
            if (scriptPaths.Count == 0 && !enterRepl)
            {
                enterRepl = true;
            }

            Console.WriteLine($"AttoLisp Interpreter v{typeof(Program).Assembly.GetName().Version?.ToString(3)}");
            if (traceEval)
            {
                Console.WriteLine("[trace] Evaluation tracing enabled");
            }
            if (traceParse)
            {
                Console.WriteLine("[trace] Parse tracing enabled");
            }

            var evaluator = new Evaluator(traceEval, traceParse);

            // Load stdlib if present in working directory
            var stdlibPath = Path.Combine(AppContext.BaseDirectory, "stdlib.al");
            if (File.Exists(stdlibPath))
            {
                RunFile(evaluator, stdlibPath, "standard library", traceParse: false);
            }

            if (scriptPaths.Count > 0)
            {
                foreach (var path in scriptPaths)
                {
                    if (!File.Exists(path))
                    {
                        Console.ForegroundColor = ConsoleColor.Yellow;
                        Console.WriteLine($"Warning: File not found: {path}");
                        Console.ResetColor();
                        continue;
                    }

                    RunFile(evaluator, path, Path.GetFileName(path), traceParse);
                }
                
                if (!enterRepl)
                {
                    // Scripts executed, no REPL requested, exit
                    return;
                }
                
                Console.WriteLine();
                Console.WriteLine("Entering REPL...");
            }

            Console.WriteLine("Type 'exit' or 'quit' to exit");
            Console.WriteLine();

            while (true)
            {
                try
                {
                    Console.Write("lisp> ");
                    var input = Console.ReadLine();

                    if (string.IsNullOrWhiteSpace(input))
                        continue;

                    input = input.Trim();

                    if (input.Equals("exit", StringComparison.OrdinalIgnoreCase) ||
                        input.Equals("quit", StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine("Goodbye!");
                        break;
                    }

                    var tokenizer = new Tokenizer(input);
                    var tokens = tokenizer.Tokenize();

                    var parser = new Parser(tokens);
                    var expr = parser.Parse();

                    if (traceParse && expr is LispList list)
                    {
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine("[parse repl]");
                        Console.ResetColor();
                        evaluator.PrettyPrintForm(expr);
                    }

                    var result = evaluator.Eval(expr);

                    // Always show the result in the interactive REPL, even if it is nil
                    Console.WriteLine($"=> {result}");
                }
                catch (Exception ex)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"Error: {ex.Message}");
                    Console.ResetColor();
                }

                Console.WriteLine();
            }
        }

        // Evaluates every form in a file for its side effects; results are not printed.
        private static void RunFile(Evaluator evaluator, string path, string label, bool traceParse)
        {
            List<LispValue> exprs;
            try
            {
                exprs = ParseFile(path);
            }
            catch (IOException ex)
            {
                WriteError($"Cannot read {label}: {ex.Message}");
                return;
            }
            catch (UnauthorizedAccessException ex)
            {
                WriteError($"Cannot read {label}: {ex.Message}");
                return;
            }
            catch (Exception ex)
            {
                WriteFriendlyParseError(label, ex);
                return;
            }

            try
            {
                foreach (var expr in exprs)
                {
                    if (traceParse)
                    {
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine($"[parse {label}]");
                        Console.ResetColor();
                        evaluator.PrettyPrintForm(expr);
                    }

                    evaluator.Eval(expr);
                }
            }
            catch (Exception ex)
            {
                WriteError($"Error while running {label}: {ex.Message}");
            }
        }

        private static void WriteError(string message)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine(message);
            Console.ResetColor();
        }

        internal static List<LispValue> ParseFile(string path)
        {
            var source = File.ReadAllText(path);
            return ParseSource(source);
        }

        internal static List<LispValue> ParseSource(string source)
        {
            var tokenizer = new Tokenizer(source);
            var tokens = tokenizer.Tokenize();
            var parser = new Parser(tokens);
            return parser.ParseAll();
        }

        private static void WriteFriendlyParseError(string sourceLabel, Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;

            // Try to extract line/column information from the message, if present
            // Expected pattern from Parser: "Expected ')' at end of list (line X, col Y)"
            var msg = ex.Message ?? string.Empty;
            var lineInfo = "";
            var idx = msg.IndexOf("(line ", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                lineInfo = msg.Substring(idx).TrimEnd('.');
                msg = msg.Substring(0, idx).TrimEnd();
            }

            Console.WriteLine($"Syntax error while reading {sourceLabel}: {msg}.");
            if (!string.IsNullOrEmpty(lineInfo))
            {
                Console.WriteLine($"Location: {lineInfo}.");
                Console.WriteLine("Hint: The list that ends here most likely started earlier in the file; check for a missing ')' before this position.");
            }

            Console.ResetColor();
        }
    }
}

