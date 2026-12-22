namespace AttoLisp
{
    /// <summary>A global variable. Cells are never removed, so symbols can cache them.</summary>
    internal sealed class GlobalCell
    {
        public readonly Environment Owner;
        public LispValue Value;

        public GlobalCell(Environment owner, LispValue value)
        {
            Owner = owner;
            Value = value;
        }
    }

    /// <summary>
    /// Variable bindings. The global environment (no parent) uses a dictionary; local ones
    /// hold only a few variables, so they use arrays searched linearly.
    /// </summary>
    public class Environment
    {
        private readonly Environment? _parent;
        private readonly Dictionary<string, GlobalCell>? _globals;
        private string[] _names = Array.Empty<string>();
        private LispValue[] _values = Array.Empty<LispValue>();
        private int _count;

        public Environment(Environment? parent = null)
        {
            _parent = parent;
            if (parent == null) _globals = new Dictionary<string, GlobalCell>();
        }

        // For function calls. The names array is shared by all calls of a function and is
        // never written: it is full, so defining another variable reallocates first.
        internal Environment(Environment parent, string[] names, LispValue[] values)
        {
            _parent = parent;
            _names = names;
            _values = values;
            _count = names.Length;
        }

        // Searches backwards so that the last of any duplicate parameters wins.
        private int IndexOf(string name)
        {
            var names = _names;
            for (int i = _count - 1; i >= 0; i--)
                if (names[i] == name) return i;
            return -1;
        }

        public void Define(string name, LispValue value)
        {
            if (_globals != null)
            {
                if (_globals.TryGetValue(name, out var cell)) cell.Value = value;
                else _globals.Add(name, new GlobalCell(this, value));
                return;
            }

            int i = IndexOf(name);
            if (i >= 0)
            {
                _values[i] = value;
                return;
            }

            if (_count == _names.Length)
            {
                int capacity = Math.Max(2, _count * 2);
                Array.Resize(ref _names, capacity);
                Array.Resize(ref _values, capacity);
            }
            _names[_count] = name;
            _values[_count++] = value;
        }

        public LispValue? Lookup(string name)
        {
            var env = this;
            for (; env._globals == null; env = env._parent!)
            {
                int i = env.IndexOf(name);
                if (i >= 0) return env._values[i];
            }
            return env._globals.TryGetValue(name, out var cell) ? cell.Value : null;
        }

        internal LispValue? Lookup(LispSymbol symbol)
        {
            var name = symbol.Name;
            var env = this;
            for (; env._globals == null; env = env._parent!)
            {
                int i = env.IndexOf(name);
                if (i >= 0) return env._values[i];
            }

            var cell = symbol.Global;
            if (cell == null || cell.Owner != env)
            {
                if (!env._globals.TryGetValue(name, out cell)) return null;
                symbol.Global = cell;
            }
            return cell.Value;
        }

        public void Set(string name, LispValue value)
        {
            var env = this;
            for (; env._globals == null; env = env._parent!)
            {
                int i = env.IndexOf(name);
                if (i >= 0)
                {
                    env._values[i] = value;
                    return;
                }
            }

            if (!env._globals.TryGetValue(name, out var cell))
                throw new Exception($"Undefined variable: {name}");
            cell.Value = value;
        }
    }

    public class Evaluator
    {
        private readonly Environment _globalEnv;
        private readonly bool _trace;
        private readonly bool _traceParse;
        private int _traceDepth;

        public Evaluator(bool trace = false, bool traceParse = false)
        {
            _globalEnv = new Environment();
            _trace = trace;
            _traceParse = traceParse;
            _traceDepth = 0;
            InitializeGlobalEnvironment();
        }

        private void Trace(string message)
        {
            if (_trace)
            {
                var indent = new string(' ', _traceDepth * 2);
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"{indent}{message}");
                Console.ResetColor();
            }
        }

        public void PrettyPrintForm(LispValue value, int indent = 0)
        {
            CheckStack();
            var indentStr = new string(' ', indent * 2);

            switch (value)
            {
                case LispList list:
                    if (list.Elements.Count == 0)
                    {
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine(indentStr + "()");
                        Console.ResetColor();
                        return;
                    }

                    // Simple list: all atoms, print on one line
                    if (list.Elements.All(e => e is not LispList))
                    {
                        var parts = list.Elements.Select(e => e.ToString());
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine(indentStr + "(" + string.Join(" ", parts) + ")");
                        Console.ResetColor();
                        return;
                    }

                    // Complex list: head + nested lists
                    if (list.Elements[0] is LispSymbol sym)
                    {
                        // Print head and any immediate atomic args on first line
                        var headLine = indentStr + "(" + sym.Name;
                        int i = 1;
                        for (; i < list.Elements.Count && list.Elements[i] is not LispList; i++)
                        {
                            headLine += " " + list.Elements[i];
                        }

                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine(headLine); // no closing paren yet
                        Console.ResetColor();

                        // Print remaining elements
                        for (; i < list.Elements.Count; i++)
                        {
                            PrettyPrintForm(list.Elements[i], indent + 1);
                        }

                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine(indentStr + ")");
                        Console.ResetColor();
                    }
                    else
                    {
                        // Generic list
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine(indentStr + "(");
                        Console.ResetColor();

                        foreach (var el in list.Elements)
                        {
                            PrettyPrintForm(el, indent + 1);
                        }

                        Console.ForegroundColor = ConsoleColor.DarkGray;
                        Console.WriteLine(indentStr + ")");
                        Console.ResetColor();
                    }
                    break;

                default:
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.WriteLine(indentStr + value);
                    Console.ResetColor();
                    break;
            }
        }

        private void InitializeGlobalEnvironment()
        {
            // Boolean literals
            _globalEnv.Define("t", LispBoolean.True);
            _globalEnv.Define("nil", LispBoolean.False);

            // Arithmetic operations supporting integers (BigInteger) and decimals
            _globalEnv.Define("+", new LispFunction("+", args =>
            {
                bool anyDecimal = HasDecimal(args);
                if (args.Count == 0) return anyDecimal ? new LispDecimal(0m) : new LispInteger(System.Numerics.BigInteger.Zero);
                if (anyDecimal)
                {
                    decimal sum = 0m;
                    foreach (var arg in args)
                    {
                        sum += ToDecimal(arg);
                    }
                    return new LispDecimal(sum);
                }
                else
                {
                    System.Numerics.BigInteger sum = System.Numerics.BigInteger.Zero;
                    foreach (var arg in args)
                    {
                        sum += ToBigInt(arg);
                    }
                    return new LispInteger(sum);
                }
            }));

            _globalEnv.Define("-", new LispFunction("-", args =>
            {
                if (args.Count == 0)
                    throw new Exception("- requires at least one argument");

                bool anyDecimal = HasDecimal(args);
                if (args.Count == 1)
                {
                    return anyDecimal ? new LispDecimal(-ToDecimal(args[0])) : new LispInteger(-ToBigInt(args[0]));
                }

                if (anyDecimal)
                {
                    decimal result = ToDecimal(args[0]);
                    for (int i = 1; i < args.Count; i++) result -= ToDecimal(args[i]);
                    return new LispDecimal(result);
                }
                else
                {
                    var result = ToBigInt(args[0]);
                    for (int i = 1; i < args.Count; i++) result -= ToBigInt(args[i]);
                    return new LispInteger(result);
                }
            }));

            _globalEnv.Define("*", new LispFunction("*", args =>
            {
                bool anyDecimal = HasDecimal(args);
                if (anyDecimal)
                {
                    decimal product = 1m;
                    foreach (var arg in args) product *= ToDecimal(arg);
                    return new LispDecimal(product);
                }
                else
                {
                    System.Numerics.BigInteger product = System.Numerics.BigInteger.One;
                    if (args.Count == 0) return new LispInteger(product);
                    foreach (var arg in args) product *= ToBigInt(arg);
                    return new LispInteger(product);
                }
            }));

            _globalEnv.Define("/", new LispFunction("/", args =>
            {
                if (args.Count == 0)
                    throw new Exception("/ requires at least one argument");

                decimal result = ToDecimal(args[0]);
                if (args.Count == 1)
                {
                    if (result == 0m) throw new Exception("Division by zero");
                    return new LispDecimal(1m / result);
                }
                for (int i = 1; i < args.Count; i++)
                {
                    var d = ToDecimal(args[i]);
                    if (d == 0m) throw new Exception("Division by zero");
                    result /= d;
                }
                return new LispDecimal(result);
            }));

            // Comparison operations
            _globalEnv.Define("=", new LispFunction("=", args =>
            {
                if (args.Count < 2)
                    throw new Exception("= requires at least two arguments");

                for (int i = 1; i < args.Count; i++)
                {
                    if (!AreEqual(args[0], args[i]))
                        return LispBoolean.False;
                }
                return LispBoolean.True;
            }));

            _globalEnv.Define("<", new LispFunction("<", args =>
            {
                if (args.Count < 2)
                    throw new Exception("< requires at least two arguments");

                for (int i = 1; i < args.Count; i++)
                {
                    if (!IsLessThan(args[i - 1], args[i]))
                        return LispBoolean.False;
                }
                return LispBoolean.True;
            }));

            _globalEnv.Define(">", new LispFunction(">", args =>
            {
                if (args.Count < 2)
                    throw new Exception("> requires at least two arguments");

                for (int i = 1; i < args.Count; i++)
                {
                    if (!IsLessThan(args[i], args[i - 1]))
                        return LispBoolean.False;
                }
                return LispBoolean.True;
            }));

            _globalEnv.Define("<=", new LispFunction("<=", args =>
            {
                if (args.Count < 2)
                    throw new Exception("<= requires at least two arguments");

                for (int i = 1; i < args.Count; i++)
                {
                    var a = args[i - 1];
                    var b = args[i];
                    // if a > b then a <= b is false
                    if (IsLessThan(b, a) && !AreEqual(a, b))
                        return LispBoolean.False;
                }
                return LispBoolean.True;
            }));

            _globalEnv.Define(">=", new LispFunction(">=", args =>
            {
                if (args.Count < 2)
                    throw new Exception(">= requires at least two arguments");

                for (int i = 1; i < args.Count; i++)
                {
                    var a = args[i - 1];
                    var b = args[i];
                    // if a < b then a >= b is false
                    if (IsLessThan(a, b) && !AreEqual(a, b))
                        return LispBoolean.False;
                }
                return LispBoolean.True;
            }));

            // String operations
            _globalEnv.Define("concat", new LispFunction("concat", args =>
            {
                var result = string.Concat(args.Select(a =>
                {
                    if (a is LispString str)
                        return str.Value;
                    return a.ToString();
                }));
                return new LispString(result);
            }));

            _globalEnv.Define("str-length", new LispFunction("str-length", args =>
            {
                if (args.Count != 1 || args[0] is not LispString str)
                    throw new Exception("str-length expects a single string argument");
                return new LispInteger(new System.Numerics.BigInteger(str.Value.Length));
            }));

            // Additional string operations
            _globalEnv.Define("substr", new LispFunction("substr", args =>
            {
                if (args.Count != 3 || args[0] is not LispString s)
                    throw new Exception("substr expects (string start length)");
                var i = ToInt32(args[1]);
                var len = ToInt32(args[2]);
                if (i < 0 || len < 0 || i > s.Value.Length) return new LispString("");
                var maxLen = Math.Min(len, s.Value.Length - i);
                return new LispString(s.Value.Substring(i, maxLen));
            }));

            _globalEnv.Define("index-of", new LispFunction("index-of", args =>
            {
                if (args.Count != 2 || args[0] is not LispString s || args[1] is not LispString n)
                    throw new Exception("index-of expects (string needle)");
                var idx = s.Value.IndexOf(n.Value, StringComparison.Ordinal);
                return new LispInteger(new System.Numerics.BigInteger(idx));
            }));

            _globalEnv.Define("to-lower", new LispFunction("to-lower", args =>
            {
                if (args.Count != 1 || args[0] is not LispString s)
                    throw new Exception("to-lower expects a single string argument");
                return new LispString(s.Value.ToLowerInvariant());
            }));


            // Date operations
            _globalEnv.Define("now", new LispFunction("now", args =>
            {
                if (args.Count != 0)
                    throw new Exception("now expects no arguments");
                return new LispDate(DateTime.Now);
            }));

            _globalEnv.Define("date-year", new LispFunction("date-year", args =>
            {
                if (args.Count != 1 || args[0] is not LispDate date)
                    throw new Exception("date-year expects a single date argument");
                return new LispInteger(new System.Numerics.BigInteger(date.Value.Year));
            }));

            _globalEnv.Define("date-month", new LispFunction("date-month", args =>
            {
                if (args.Count != 1 || args[0] is not LispDate date)
                    throw new Exception("date-month expects a single date argument");
                return new LispInteger(new System.Numerics.BigInteger(date.Value.Month));
            }));

            _globalEnv.Define("date-day", new LispFunction("date-day", args =>
            {
                if (args.Count != 1 || args[0] is not LispDate date)
                    throw new Exception("date-day expects a single date argument");
                return new LispInteger(new System.Numerics.BigInteger(date.Value.Day));
            }));

            // List operations
            _globalEnv.Define("list", new LispFunction("list", args =>
            {
                return new LispList(new List<LispValue>(args));
            }));

            _globalEnv.Define("car", new LispFunction("car", args =>
            {
                if (args.Count != 1 || args[0] is not LispList list)
                    throw new Exception("car expects a single list argument");
                return list.Count == 0 ? LispNil.Instance : list.First;
            }));

            _globalEnv.Define("cdr", new LispFunction("cdr", args =>
            {
                if (args.Count != 1 || args[0] is not LispList list)
                    throw new Exception("cdr expects a single list argument");
                return list.Count == 0 ? LispNil.Instance : list.Rest;
            }));

            _globalEnv.Define("cons", new LispFunction("cons", args =>
            {
                if (args.Count != 2)
                    throw new Exception("cons expects exactly two arguments");
                
                if (args[1] is LispList list)
                    return LispList.Cons(args[0], list);
                return new LispList(new List<LispValue> { args[0], args[1] });
            }));

            // Empty? predicate
            _globalEnv.Define("empty?", new LispFunction("empty?", args =>
            {
                if (args.Count != 1)
                    throw new Exception("empty? expects exactly one argument");
                var x = args[0];
                if (x is LispNil)
                    return LispBoolean.True;
                if (x is LispList lst)
                    return lst.Count == 0 ? LispBoolean.True : LispBoolean.False;
                return LispBoolean.False;
            }));

            _globalEnv.Define("length", new LispFunction("length", args =>
            {
                if (args.Count == 1 && args[0] is LispNil)
                    return new LispInteger(System.Numerics.BigInteger.Zero);
                if (args.Count != 1 || args[0] is not LispList list)
                    throw new Exception("length expects a single list argument");
                return new LispInteger(new System.Numerics.BigInteger(list.Count));
            }));

            // Type predicate: list?
            _globalEnv.Define("list?", new LispFunction("list?", args =>
            {
                if (args.Count != 1)
                    throw new Exception("list? expects exactly one argument");
                return args[0] is LispList ? LispBoolean.True : LispBoolean.False;
            }));

            // Type predicate: number?
            _globalEnv.Define("number?", new LispFunction("number?", args =>
            {
                if (args.Count != 1)
                    throw new Exception("number? expects exactly one argument");
                return args[0] is LispInteger or LispDecimal ? LispBoolean.True : LispBoolean.False;
            }));

            // Special forms and utility
            _globalEnv.Define("print", new LispFunction("print", args =>
            {
                foreach (var arg in args)
                {
                    Console.Write(arg.ToString());
                }
                Console.WriteLine();
                return LispNil.Instance;
            }));

            // Logical operations
            _globalEnv.Define("not", new LispFunction("not", args =>
            {
                if (args.Count != 1) throw new Exception("not expects exactly one argument");
                return IsTruthy(args[0]) ? LispBoolean.False : LispBoolean.True;
            }));
            
            _globalEnv.Define("xor", new LispFunction("xor", args =>
            {
                if (args.Count != 2) throw new Exception("xor expects exactly two arguments");
                return (IsTruthy(args[0]) ^ IsTruthy(args[1])) ? LispBoolean.True : LispBoolean.False;
            }));

            // List access function
            _globalEnv.Define("nth", new LispFunction("nth", args =>
            {
                if (args.Count != 2)
                    throw new Exception("nth expects exactly two arguments");
                if (args[0] is not LispList list)
                    throw new Exception("nth expects a list as the first argument");
                var index = ToInt32(args[1]);
                if (index < 0 || index >= list.Count)
                    return LispNil.Instance;
                return list.ElementAt(index);
            }));

            // Convert string to number
            _globalEnv.Define("number", new LispFunction("number", args =>
            {
                if (args.Count != 1)
                    throw new Exception("number expects exactly one argument");
                if (args[0] is LispString str)
                {
                    if (str.Value.Contains('.'))
                    {
                        if (decimal.TryParse(str.Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var d))
                            return new LispDecimal(d);
                    }
                    else
                    {
                        if (System.Numerics.BigInteger.TryParse(str.Value, System.Globalization.CultureInfo.InvariantCulture, out var bi))
                            return new LispInteger(bi);
                    }
                    throw new Exception($"Cannot convert '{str.Value}' to number");
                }
                if (args[0] is LispInteger || args[0] is LispDecimal)
                    return args[0];
                throw new Exception("number expects a string or number argument");
            }));

            // Create symbol from string
            _globalEnv.Define("symbol", new LispFunction("symbol", args =>
            {
                if (args.Count != 1)
                    throw new Exception("symbol expects exactly one argument");
                if (args[0] is LispString str)
                    return new LispSymbol(str.Value);
                if (args[0] is LispSymbol sym)
                    return sym;
                throw new Exception("symbol expects a string argument");
            }));

            // Trigonometric and math functions
            _globalEnv.Define("sin", new LispFunction("sin", args =>
            {
                if (args.Count != 1) throw new Exception("sin expects exactly one argument");
                var x = (double)ToDecimal(args[0]);
                return new LispDecimal((decimal)Math.Sin(x));
            }));

            _globalEnv.Define("cos", new LispFunction("cos", args =>
            {
                if (args.Count != 1) throw new Exception("cos expects exactly one argument");
                var x = (double)ToDecimal(args[0]);
                return new LispDecimal((decimal)Math.Cos(x));
            }));

            _globalEnv.Define("tan", new LispFunction("tan", args =>
            {
                if (args.Count != 1) throw new Exception("tan expects exactly one argument");
                var x = (double)ToDecimal(args[0]);
                return new LispDecimal((decimal)Math.Tan(x));
            }));

            _globalEnv.Define("sqrt", new LispFunction("sqrt", args =>
            {
                if (args.Count != 1) throw new Exception("sqrt expects exactly one argument");
                var x = ToDecimal(args[0]);
                if (x < 0m) throw new Exception("sqrt domain error: negative input");
                return new LispDecimal((decimal)Math.Sqrt((double)x));
            }));

            _globalEnv.Define("exp", new LispFunction("exp", args =>
            {
                if (args.Count != 1) throw new Exception("exp expects exactly one argument");
                var x = (double)ToDecimal(args[0]);
                return new LispDecimal((decimal)Math.Exp(x));
            }));

            _globalEnv.Define("log", new LispFunction("log", args =>
            {
                if (args.Count == 1)
                {
                    var x = ToDecimal(args[0]);
                    if (x <= 0m) throw new Exception("log domain error: non-positive input");
                    return new LispDecimal((decimal)Math.Log((double)x));
                }
                if (args.Count == 2)
                {
                    var x = ToDecimal(args[0]);
                    var @base = ToDecimal(args[1]);
                    if (x <= 0m || @base <= 0m || @base == 1m)
                        throw new Exception("log domain error: invalid base or input");
                    return new LispDecimal((decimal)(Math.Log((double)x, (double)@base)));
                }
                throw new Exception("log expects one or two arguments");
            }));

            _globalEnv.Define("min", new LispFunction("min", args =>
            {
                if (args.Count == 0) throw new Exception("min expects at least one argument");
                bool anyDecimal = HasDecimal(args);
                if (anyDecimal)
                {
                    decimal m = ToDecimal(args[0]);
                    for (int i = 1; i < args.Count; i++)
                    {
                        var v = ToDecimal(args[i]);
                        if (v < m) m = v;
                    }
                    return new LispDecimal(m);
                }
                else
                {
                    var m = ToBigInt(args[0]);
                    for (int i = 1; i < args.Count; i++)
                    {
                        var v = ToBigInt(args[i]);
                        if (v < m) m = v;
                    }
                    return new LispInteger(m);
                }
            }));

            _globalEnv.Define("max", new LispFunction("max", args =>
            {
                if (args.Count == 0) throw new Exception("max expects at least one argument");
                bool anyDecimal = HasDecimal(args);
                if (anyDecimal)
                {
                    decimal m = ToDecimal(args[0]);
                    for (int i = 1; i < args.Count; i++)
                    {
                        var v = ToDecimal(args[i]);
                        if (v > m) m = v;
                    }
                    return new LispDecimal(m);
                }
                else
                {
                    var m = ToBigInt(args[0]);
                    for (int i = 1; i < args.Count; i++)
                    {
                        var v = ToBigInt(args[i]);
                        if (v > m) m = v;
                    }
                    return new LispInteger(m);
                }
            }));
        }

        private static bool HasDecimal(List<LispValue> args)
        {
            foreach (var arg in args)
                if (arg is LispDecimal) return true;
            return false;
        }

        private bool AreEqual(LispValue a, LispValue b)
        {
            if (a is LispInteger ia && b is LispInteger ib)
                return ia.Value == ib.Value;

            if (a is LispDecimal da && b is LispDecimal db)
                return da.Value == db.Value;

            if (a is LispInteger i2 && b is LispDecimal d2) return (decimal)i2.Value == d2.Value;
            if (a is LispDecimal d3 && b is LispInteger i3) return d3.Value == (decimal)i3.Value;
            
            if (a is LispString strA && b is LispString strB)
                return strA.Value == strB.Value;
            
            if (a is LispDate dateA && b is LispDate dateB)
                return dateA.Value == dateB.Value;
            
            if (a is LispSymbol symA && b is LispSymbol symB)
                return symA.Name == symB.Name;

            return a == b;
        }

        private static bool IsTruthy(LispValue v)
        {
            if (v is LispBoolean b) return b.Value;
            if (v is LispNil) return false;
            return true;
        }

        private bool IsLessThan(LispValue a, LispValue b)
        {
            // Treat nil as minimal value to avoid errors in list-processing predicates
            if (a is LispNil && b is LispNil) return false;
            if (a is LispNil)
            {
                // nil < anything else
                return true;
            }
            if (b is LispNil)
            {
                // anything else !< nil
                return false;
            }
            if (a is LispInteger ia && b is LispInteger ib)
                return ia.Value < ib.Value;

            if (a is LispDecimal da && b is LispDecimal db)
                return da.Value < db.Value;

            if (a is LispInteger i2 && b is LispDecimal d2) return (decimal)i2.Value < d2.Value;
            if (a is LispDecimal d3 && b is LispInteger i3) return d3.Value < (decimal)i3.Value;
            
            if (a is LispString strA && b is LispString strB)
                return string.Compare(strA.Value, strB.Value) < 0;
            
            if (a is LispDate dateA && b is LispDate dateB)
                return dateA.Value < dateB.Value;

            throw new Exception($"Cannot compare {a.GetType().Name} and {b.GetType().Name}");
        }

        private static System.Numerics.BigInteger ToBigInt(LispValue v)
        {
            return v switch
            {
                LispNil => System.Numerics.BigInteger.Zero,
                LispInteger li => li.Value,
                LispDecimal ld => new System.Numerics.BigInteger(ld.Value),
                _ => throw new Exception($"Expected number, got {v.GetType().Name}")
            };
        }

        private static decimal ToDecimal(LispValue v)
        {
            return v switch
            {
                LispNil => 0m,
                LispDecimal ld => ld.Value,
                LispInteger li => (decimal)li.Value,
                _ => throw new Exception($"Expected number, got {v.GetType().Name}")
            };
        }

        private static int ToInt32(LispValue v)
        {
            return v switch
            {
                LispInteger li => (int)li.Value,
                LispDecimal ld => (int)ld.Value,
                _ => throw new Exception($"Expected number, got {v.GetType().Name}")
            };
        }

        /// <summary>
        /// Throws an ordinary, catchable error while there is still stack left. A real
        /// stack overflow would terminate the process.
        /// </summary>
        internal static void CheckStack()
        {
            if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new Exception("Recursion too deep: out of stack space");
        }

        public LispValue Eval(LispValue expr, Environment? env = null)
        {
            env ??= _globalEnv;
            if (!_trace)
            {
                if (expr is LispSymbol symbol) return EvalSymbol(symbol, env);
                if (expr is not LispList) return expr;
                CheckStack();
                return Run(expr, env);
            }

            CheckStack();
            Trace(expr.ToString());
            _traceDepth++;
            LispValue result = LispNil.Instance;
            try { return result = Run(expr, env); }
            finally { _traceDepth--; Trace($"=> {result}"); }
        }

        // Applies a closure from native code. Lisp-to-Lisp calls are entered by Run directly.
        internal LispValue Apply(List<LispValue> body, Environment env)
        {
            for (int i = 0; i < body.Count - 1; i++) Eval(body[i], env);
            return Eval(body[^1], env);
        }

        // Evaluates in a loop: tail expressions replace expr/env instead of recursing,
        // so tail calls use no C# stack.
        private LispValue Run(LispValue expr, Environment env)
        {
            // and/or map any falsy final value to nil; remember that across tail calls.
            bool falsyToNil = false;
            while (true)
            {
                LispValue value;
                if (expr is LispSymbol sym) value = EvalSymbol(sym, env);
                else if (expr is LispList list && list.Count > 0)
                {
                    if (Step(list, ref expr, ref env, ref falsyToNil) is not { } done)
                    {
                        if (_trace) Trace($"tail: {expr}");
                        continue;
                    }
                    value = done;
                }
                else value = expr;
                return falsyToNil && !IsTruthy(value) ? LispNil.Instance : value;
            }
        }

        // Returns a finished value, or null after setting expr/env to the tail expression.
        private LispValue? Step(LispList list, ref LispValue expr, ref Environment env, ref bool falsyToNil)
        {
            var e = list.Elements;
            if (e[0] is LispSymbol symbol)
            {
                switch (symbol.Form)
                {
                    case SpecialForm.Quote:
                        if (e.Count != 2) throw new Exception("quote expects exactly one argument");
                        return e[1];
                    case SpecialForm.If:
                        if (e.Count < 3 || e.Count > 4)
                            throw new Exception("if expects 2 or 3 arguments: (if condition then-expr [else-expr])");
                        if (IsTruthy(Eval(e[1], env))) { expr = e[2]; return null; }
                        if (e.Count == 4) { expr = e[3]; return null; }
                        return LispNil.Instance;
                    case SpecialForm.And:
                        if (e.Count == 1) return LispBoolean.True;
                        for (int i = 1; i < e.Count - 1; i++)
                            if (!IsTruthy(Eval(e[i], env))) return LispNil.Instance;
                        falsyToNil = true; expr = e[^1]; return null;
                    case SpecialForm.Or:
                        if (e.Count == 1) return LispNil.Instance;
                        for (int i = 1; i < e.Count - 1; i++)
                        {
                            var v = Eval(e[i], env);
                            if (IsTruthy(v)) return v;
                        }
                        falsyToNil = true; expr = e[^1]; return null;
                    case SpecialForm.Define: return EvalDefine(list, env);
                    case SpecialForm.Set: return EvalSet(list, env);
                    case SpecialForm.Lambda: return EvalLambda(list, env);
                    case SpecialForm.Cond:
                        if (e.Count < 2) throw new Exception("cond expects at least one clause");
                        for (int i = 1; i < e.Count; i++)
                        {
                            if (e[i] is not LispList clause || clause.Elements.Count == 0)
                                throw new Exception("cond clauses must be non-empty lists");
                            var c = clause.Elements;
                            if (c[0] is LispSymbol { Name: "else" })
                            {
                                if (c.Count == 1) throw new Exception("cond else clause requires an expression");
                                return Body(c, 1, env, ref expr);
                            }
                            var test = Eval(c[0], env);
                            if (IsTruthy(test))
                            {
                                // A clause with only a test yields the test's value.
                                return c.Count == 1 ? test : Body(c, 1, env, ref expr);
                            }
                        }
                        return LispNil.Instance;
                    case SpecialForm.Let: env = BindLet(list, env); return Body(e, 2, env, ref expr);
                    case SpecialForm.LetStar: env = BindLetStar(list, env); return Body(e, 2, env, ref expr);
                    case SpecialForm.LetRec: env = BindLetRec(list, env); return Body(e, 2, env, ref expr);
                }
            }

            var func = Eval(e[0], env);
            if (func is not LispFunction function)
                throw new Exception($"Cannot call {func.GetType().Name} as a function");
            if (function is not LispClosure closure)
            {
                var args = new List<LispValue>(e.Count - 1);
                for (int i = 1; i < e.Count; i++) args.Add(Eval(e[i], env));
                return function.Implementation(args);
            }

            // The evaluated arguments become the variables of the new environment.
            var values = e.Count == 1 ? Array.Empty<LispValue>() : new LispValue[e.Count - 1];
            for (int i = 0; i < values.Length; i++) values[i] = Eval(e[i + 1], env);
            env = closure.Bind(values);
            return Body(closure.Body, 0, env, ref expr);
        }

        // Evaluates all but the last form; the last becomes the tail expression.
        private LispValue? Body(List<LispValue> forms, int start, Environment env, ref LispValue expr)
        {
            for (int i = start; i < forms.Count - 1; i++) Eval(forms[i], env);
            expr = forms[^1];
            return null;
        }

        private LispValue EvalSymbol(LispSymbol symbol, Environment env)
        {
            var value = env.Lookup(symbol);
            if (value == null)
                throw new Exception($"Undefined symbol: {symbol.Name}");
            return value;
        }

        // let: evaluates all binding values in the outer environment, then
        // creates a new environment with all bindings available to the body.
        // (let ((x 1) (y (+ x 1))) body) -- y does NOT see x here.
        private Environment BindLet(LispList list, Environment env)
        {
            // (let ((name value) ...) body...)
            if (list.Elements.Count < 3)
                throw new Exception("let expects a bindings list and at least one body expression");

            if (list.Elements[1] is not LispList bindingsList)
                throw new Exception("let expects a list of bindings as its first argument");

            var localEnv = new Environment(env);

            foreach (var bindingVal in bindingsList.Elements)
            {
                if (bindingVal is not LispList binding || binding.Elements.Count != 2)
                    throw new Exception("let bindings must be lists of the form (name value)");

                if (binding.Elements[0] is not LispSymbol nameSym)
                    throw new Exception("let binding name must be a symbol");

                var value = Eval(binding.Elements[1], env); // evaluate in outer env
                localEnv.Define(nameSym.Name, value);
            }

            return localEnv;
        }

        // let*: evaluates bindings sequentially; each value expression sees the
        // bindings introduced earlier in the same let*.
        // (let* ((x 1) (y (+ x 1))) body) -- y sees x here.
        private Environment BindLetStar(LispList list, Environment env)
        {
            // (let* ((name value) ...) body...)
            if (list.Elements.Count < 3)
                throw new Exception("let* expects a bindings list and at least one body expression");

            if (list.Elements[1] is not LispList bindingsList)
                throw new Exception("let* expects a list of bindings as its first argument");

            var localEnv = new Environment(env);

            foreach (var bindingVal in bindingsList.Elements)
            {
                if (bindingVal is not LispList binding || binding.Elements.Count != 2)
                    throw new Exception("let* bindings must be lists of the form (name value)");

                if (binding.Elements[0] is not LispSymbol nameSym)
                    throw new Exception("let* binding name must be a symbol");

                // In let*, each value is evaluated in the environment that already
                // includes all previous bindings in this let*.
                var value = Eval(binding.Elements[1], localEnv);
                localEnv.Define(nameSym.Name, value);
            }

            return localEnv;
        }

        // letrec: all names are visible in all value expressions (mutually
        // recursive bindings). We first create placeholders for all names in a
        // new environment, then evaluate each value in that environment and
        // assign into the existing bindings.
        private Environment BindLetRec(LispList list, Environment env)
        {
            // (letrec ((name value) ...) body...)
            if (list.Elements.Count < 3)
                throw new Exception("letrec expects a bindings list and at least one body expression");

            if (list.Elements[1] is not LispList bindingsList)
                throw new Exception("letrec expects a list of bindings as its first argument");

            var localEnv = new Environment(env);

            // First pass: define all names with a temporary value so they are
            // visible (possibly self- or mutually recursive) in all value expressions.
            foreach (var bindingVal in bindingsList.Elements)
            {
                if (bindingVal is not LispList binding || binding.Elements.Count != 2)
                    throw new Exception("letrec bindings must be lists of the form (name value)");

                if (binding.Elements[0] is not LispSymbol nameSym)
                    throw new Exception("letrec binding name must be a symbol");

                // Use nil as an initial placeholder.
                localEnv.Define(nameSym.Name, LispNil.Instance);
            }

            // Second pass: evaluate each value in the localEnv (where all names exist)
            // and assign it into the existing binding using Set.
            foreach (var bindingVal in bindingsList.Elements)
            {
                var binding = (LispList)bindingVal;
                var nameSym = (LispSymbol)binding.Elements[0];
                var value = Eval(binding.Elements[1], localEnv);
                localEnv.Set(nameSym.Name, value);
            }

            return localEnv;
        }

        private LispValue EvalDefine(LispList list, Environment env)
        {
            // Support variable define: (define name value)
            // And function define sugar:
            // 1) (define name (arg1 arg2 ...) body...)
            // 2) (define (name arg1 arg2 ...) body...)

            if (list.Elements.Count < 3)
                throw new Exception("define expects at least 2 arguments");

            // Case 2: (define (name args...) body...)
            if (list.Elements[1] is LispList nameAndParams && nameAndParams.Elements.Count > 0 && nameAndParams.Elements[0] is LispSymbol nameSymbol)
            {
                var paramNames = new List<string>();
                for (int i = 1; i < nameAndParams.Elements.Count; i++)
                {
                    if (nameAndParams.Elements[i] is not LispSymbol p)
                        throw new Exception("define function parameters must be symbols");
                    paramNames.Add(p.Name);
                }

                var body = list.Elements.Skip(2).ToList();
                var fn = new LispClosure(nameSymbol.Name, paramNames.ToArray(), body, env, this);
                env.Define(nameSymbol.Name, fn);
                return fn;
            }

            // Case 1: (define name (args...) body...)
            if (list.Elements[1] is LispSymbol symbol && list.Elements[2] is LispList paramListForSugar && paramListForSugar.Elements.All(e => e is LispSymbol) && list.Elements.Count > 3)
            {
                var paramNames = new List<string>();
                foreach (var p in paramListForSugar.Elements)
                {
                    paramNames.Add(((LispSymbol)p).Name);
                }

                var body = list.Elements.Skip(3).ToList();
                if (body.Count == 0)
                    throw new Exception("define function form requires a body");

                var fn = new LispClosure(symbol.Name, paramNames.ToArray(), body, env, this);
                env.Define(symbol.Name, fn);
                return fn;
            }

            // Fallback: variable define
            if (list.Elements[1] is not LispSymbol varSymbol)
                throw new Exception("define expects a symbol as the first argument");

            var value = Eval(list.Elements[2], env);
            env.Define(varSymbol.Name, value);
            return value;
        }

        private LispValue EvalSet(LispList list, Environment env)
        {
            if (list.Elements.Count != 3)
                throw new Exception("set! expects exactly 2 arguments: (set! name value)");

            if (list.Elements[1] is not LispSymbol symbol)
                throw new Exception("set! expects a symbol as the first argument");

            var value = Eval(list.Elements[2], env);
            env.Set(symbol.Name, value);
            return value;
        }

        private LispValue EvalLambda(LispList list, Environment env)
        {
            if (list.Elements.Count < 3)
                throw new Exception("lambda expects at least 2 arguments: (lambda (params...) body...)");

            if (list.Elements[1] is not LispList paramList)
                throw new Exception("lambda expects a parameter list");

            var paramNames = new List<string>();
            foreach (var param in paramList.Elements)
            {
                if (param is not LispSymbol paramSymbol)
                    throw new Exception("lambda parameters must be symbols");
                paramNames.Add(paramSymbol.Name);
            }

            var body = list.Elements.Skip(2).ToList();

            return new LispClosure("lambda", paramNames.ToArray(), body, env, this);
        }

    }

    /// <summary>
    /// A user-defined function, kept as data so the evaluator can enter it without a C# call.
    /// </summary>
    public class LispClosure : LispFunction
    {
        private readonly string[] _parameters;
        private readonly Environment _env;

        public List<LispValue> Body { get; }

        public LispClosure(string name, string[] parameters, List<LispValue> body, Environment env, Evaluator evaluator)
            : base(name, args => evaluator.Apply(body, Bind(name, parameters, env, args.ToArray())))
        {
            _parameters = parameters;
            _env = env;
            Body = body;
        }

        public Environment Bind(LispValue[] args) => Bind(Name, _parameters, _env, args);

        private static Environment Bind(string name, string[] parameters, Environment env, LispValue[] args)
        {
            if (args.Length != parameters.Length)
                throw new Exception($"{name} expects {parameters.Length} arguments, got {args.Length}");
            return new Environment(env, parameters, args);
        }
    }
}
