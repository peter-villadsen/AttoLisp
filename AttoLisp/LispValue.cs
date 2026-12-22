using System.Numerics;

namespace AttoLisp
{
    /// <summary>
    /// Represents a value in the Lisp interpreter
    /// </summary>
    public abstract class LispValue
    {
        public abstract override string ToString();
    }

    public class LispInteger : LispValue
    {
        public BigInteger Value { get; }

        public LispInteger(BigInteger value)
        {
            Value = value;
        }

        public override string ToString() => Value.ToString();
    }

    public class LispDecimal : LispValue
    {
        public decimal Value { get; }

        public LispDecimal(decimal value)
        {
            Value = value;
        }

        public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public class LispString : LispValue
    {
        public string Value { get; }

        public LispString(string value)
        {
            Value = value;
        }

        public override string ToString() => $"\"{Value}\"";
    }

    public class LispDate : LispValue
    {
        public DateTime Value { get; }

        public LispDate(DateTime value)
        {
            Value = value;
        }

        public override string ToString() => $"#date\"{Value:yyyy-MM-dd HH:mm:ss}\"";
    }

    internal enum SpecialForm : byte
    {
        None, Quote, If, And, Or, Define, Set, Lambda, Cond, Let, LetStar, LetRec
    }

    public class LispSymbol : LispValue
    {
        public string Name { get; }

        // Resolved once here so evaluation does not compare strings.
        internal SpecialForm Form { get; }

        // The global variable this symbol last resolved to; see Environment.Lookup.
        internal GlobalCell? Global;

        public LispSymbol(string name)
        {
            Name = name;
            Form = name switch
            {
                "quote" => SpecialForm.Quote,
                "if" => SpecialForm.If,
                "and" => SpecialForm.And,
                "or" => SpecialForm.Or,
                "define" => SpecialForm.Define,
                "set!" => SpecialForm.Set,
                "lambda" => SpecialForm.Lambda,
                "cond" => SpecialForm.Cond,
                "let" => SpecialForm.Let,
                "let*" => SpecialForm.LetStar,
                "letrec" => SpecialForm.LetRec,
                _ => SpecialForm.None
            };
        }

        public override string ToString() => Name;
    }

    /// <summary>
    /// An immutable list. It is either backed by an array (parsed source, (list ...)) or is a
    /// cons cell sharing its tail with another list, so First, Rest, Cons and Count are O(1).
    /// </summary>
    public class LispList : LispValue
    {
        private readonly LispValue? _head;   // set only for cons cells
        private readonly int _offset;        // start of this list within _items
        private List<LispValue>? _items;     // backing store, or cached copy for cons cells
        private LispList? _rest;
        private long _walked;

        public int Count { get; }

        public LispList(List<LispValue> elements)
        {
            _items = elements;
            Count = elements.Count;
        }

        private LispList(List<LispValue> items, int offset)
        {
            _items = items;
            _offset = offset;
            Count = items.Count - offset;
        }

        private LispList(LispValue head, LispList rest)
        {
            _head = head;
            _rest = rest;
            Count = rest.Count + 1;
        }

        public static LispList Cons(LispValue head, LispList rest) => new LispList(head, rest);

        /// <summary>The first element. The list must not be empty.</summary>
        public LispValue First => _head ?? _items![_offset];

        /// <summary>The list without its first element. The list must not be empty.</summary>
        public LispList Rest => _rest ??= new LispList(_items!, _offset + 1);

        /// <summary>
        /// All elements as an indexable list; must not be modified, since lists share storage.
        /// O(n) the first time for a cons cell or a tail, so prefer First/Rest for traversal.
        /// </summary>
        public List<LispValue> Elements
        {
            get
            {
                if (_items != null && _offset == 0) return _items;
                if (_head == null) return _items!.GetRange(_offset, Count);

                var items = new List<LispValue>(Count);
                var node = this;
                while (node._head != null)
                {
                    items.Add(node._head);
                    node = node._rest!;
                }
                for (int i = node._offset; i < node._items!.Count; i++) items.Add(node._items[i]);
                return _items = items;
            }
        }

        /// <summary>The element at index, which must be within range.</summary>
        public LispValue ElementAt(int index)
        {
            if (_items == null)
            {
                // Follow the cells, but switch to an indexable copy once repeated
                // lookups in the same list have cost as much as making one.
                _walked += index;
                if (_walked <= Count)
                {
                    var node = this;
                    while (node._items == null && index > 0)
                    {
                        node = node._rest!;
                        index--;
                    }
                    return node._items == null ? node._head! : node._items[node._offset + index];
                }
            }
            return _items == null ? Elements[index] : _items[_offset + index];
        }

        public override string ToString()
        {
            Evaluator.CheckStack();
            return $"({string.Join(" ", Elements.Select(e => e.ToString()))})";
        }
    }

    public class LispNil : LispValue
    {
        public static readonly LispNil Instance = new LispNil();

        private LispNil() { }

        public override string ToString() => "nil";
    }

    public class LispBoolean : LispValue
    {
        public bool Value { get; }

        public static readonly LispBoolean True = new LispBoolean(true);
        public static readonly LispBoolean False = new LispBoolean(false);

        private LispBoolean(bool value)
        {
            Value = value;
        }

        public override string ToString() => Value ? "t" : "nil";
    }

    public class LispFunction : LispValue
    {
        public Func<List<LispValue>, LispValue> Implementation { get; }
        public string Name { get; }

        public LispFunction(string name, Func<List<LispValue>, LispValue> implementation)
        {
            Name = name;
            Implementation = implementation;
        }

        public override string ToString() => $"#<function:{Name}>";
    }
}
