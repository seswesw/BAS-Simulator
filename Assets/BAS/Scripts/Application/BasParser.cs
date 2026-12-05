using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BAS.Application
{
    public sealed class BasError : Exception
    {
        public int Line { get; }
        public int Column { get; }
        public BasError(int line, int column, string reason) :
            base($"Строка {line}, столбец {column} · {reason}")
        { Line = line; Column = column; }
    }

    public sealed class BasParser
    {
        public const int MaxBytes = 32768;
        internal sealed class Node
        {
            public string Op;
            public object Value;
            public int Line, Column, Depth = 1;
            public Node A, B;
            public List<Node> Yes, No;
            public BasError Error(string reason) => new BasError(Line, Column, reason);
            public Node Attach(Node a, Node b = null)
            {
                A = a;
                B = b;
                Depth = 1 + Math.Max(a?.Depth ?? 0, b?.Depth ?? 0);
                if (Depth > 32) throw Error("Глубина выражения больше 32");
                return this;
            }
        }

        readonly List<Node> tokens = new List<Node>();
        readonly HashSet<string> variables = new HashSet<string>(StringComparer.Ordinal);
        int cursor;
        Node Current => tokens[cursor];
        static bool Letter(char c) => c == '_' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z';
        static bool Digit(char c) => c >= '0' && c <= '9';
        static bool Name(string s) => s.Length != 0 && Letter(s[0]);
        static bool Reserved(string s) => s is "if" or "else" or "true" or "false" or "time" or "step"
            or "sensor_available" or "sensor_value" or "log" or "set_label" or "import" or "while"
            or "for" or "class" or "def" or "return" or "exec" or "eval";

        public static void Check(string source) => Parse(source);
        internal static List<Node> Parse(string source)
        {
            var parser = new BasParser();
            parser.Scan(source);
            var program = parser.Block(0);
            if (parser.Current.Op != "") throw parser.Current.Error("Лишний блок");
            return program;
        }

        void Scan(string source)
        {
            if (source == null || source.Length > MaxBytes) throw new BasError(1,1,"Предел исходника 32 КиБ");
            try
            {
                if (new UTF8Encoding(false,true).GetByteCount(source) > MaxBytes)
                    throw new BasError(1,1,"Предел исходника 32 КиБ");
            }
            catch (EncoderFallbackException) { throw new BasError(1,1,"Неверная кодировка UTF-8"); }
            var lines = source.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
            for (int row = 0; row < lines.Length; row++)
            {
                string s = lines[row];
                if (s.Length > 1024) throw new BasError(row+1,1025,"Строка длиннее 1024 символов");
                int i = 0;
                bool any = false;
                while (i < s.Length)
                {
                    int start = i;
                    char c = s[i++];
                    if (c == ' ') continue;
                    if (c == '#') break;
                    var t = new Node { Line = row+1, Column = start+1 };
                    if (tokens.Count >= 4096) throw t.Error("Превышено 4096 токенов");
                    if (Letter(c))
                    {
                        while (i < s.Length && (Letter(s[i]) || Digit(s[i]))) i++;
                        if (i-start > 64) throw t.Error("Слишком длинное имя");
                        t.Op = s.Substring(start,i-start);
                    }
                    else if (Digit(c))
                    {
                        while (i < s.Length && Digit(s[i])) i++;
                        if (i < s.Length && s[i] == '.')
                        {
                            i++;
                            if (i == s.Length || !Digit(s[i])) throw t.Error("Ожидалась дробная часть");
                            while (i < s.Length && Digit(s[i])) i++;
                        }
                        if (i-start > 64 || !double.TryParse(s.Substring(start,i-start),NumberStyles.AllowDecimalPoint,
                            CultureInfo.InvariantCulture,out double n) || !double.IsFinite(n)) throw t.Error("Недопустимое число");
                        t.Op = "$";
                        t.Value = n;
                    }
                    else if (c == '"')
                    {
                        while (i < s.Length && s[i] != '"')
                        {
                            if (char.IsControl(s[i]) || s[i] == '\\') throw new BasError(row+1,i+1,"Недопустимый символ строки");
                            i++;
                        }
                        if (i == s.Length) throw t.Error("Нет закрывающей кавычки");
                        if (i-start-1 > 256) throw t.Error("Литерал длиннее 256 символов");
                        t.Op = "$";
                        t.Value = s.Substring(start+1,i-start-1);
                        i++;
                    }
                    else
                    {
                        if ("+-*/(),:=<>!".IndexOf(c) < 0) throw t.Error("Символ не поддерживается");
                        if ("=<>!".IndexOf(c) >= 0 && i < s.Length && s[i] == '=') i++;
                        t.Op = s.Substring(start,i-start);
                    }
                    tokens.Add(t);
                    any = true;
                }
                if (any) tokens.Add(new Node { Op = "\n", Line = row+1, Column = s.Length+1 });
            }
            tokens.Add(new Node { Op = "", Line = lines.Length, Column = lines[lines.Length-1].Length+1 });
        }

        void Need(string op)
        {
            if (Current.Op != op) throw Current.Error(op == "\n" ? "Ожидался конец строки" : "Ожидалось " + op);
            cursor++;
        }

        List<Node> Block(int level)
        {
            if (level > 16) throw Current.Error("Не более 16 уровней условий");
            var result = new List<Node>();
            int column = 1 + 4*level;
            while (Current.Op != "" && Current.Column >= column)
            {
                var t = Current;
                if (t.Column != column) throw t.Error("Отступ блока — четыре пробела");
                cursor++;
                if (t.Op == "if")
                {
                    t.Attach(Expression());
                    Need(":");
                    Need("\n");
                    t.Yes = Block(level+1);
                    if (Current.Op == "else" && Current.Column == column)
                    {
                        cursor++;
                        Need(":");
                        Need("\n");
                        t.No = Block(level+1);
                    }
                }
                else
                {
                    if (t.Op == "log" || t.Op == "set_label")
                    {
                        Need("(");
                        t.Attach(Expression());
                        Need(")");
                    }
                    else
                    {
                        if (!Name(t.Op) || Reserved(t.Op) || Current.Op != "=")
                            throw t.Error("Неизвестная инструкция BAS Script");
                        cursor++;
                        t.Attach(Expression());
                        variables.Add(t.Op);
                        if (variables.Count > 128) throw t.Error("Больше 128 переменных");
                        t.Value = t.Op;
                        t.Op = "=";
                    }
                    Need("\n");
                }
                result.Add(t);
            }
            if (result.Count == 0) throw Current.Error("Ожидалась инструкция");
            return result;
        }

        static int Priority(string op) => op switch
        {
            "==" or "!=" or "<" or ">" or "<=" or ">=" => 1,
            "+" or "-" => 2, "*" or "/" => 3, _ => 0
        };

        Node Expression(int min = 1, int depth = 1)
        {
            if (depth > 32) throw Current.Error("Вложенность больше 32");
            var left = Current;
            cursor++;
            switch (left.Op)
            {
                case "$": case "true": case "false": break;
                case "-": left.Attach(Expression(4,depth+1)); break;
                case "(":
                    left = Expression(1,depth+1);
                    Need(")");
                    break;
                case "time": case "step": Need("("); Need(")"); break;
                case "sensor_available": case "sensor_value":
                    Need("(");
                    var channel = Expression(1,depth+1);
                    Node field = null;
                    if (left.Op == "sensor_value") { Need(","); field = Expression(1,depth+1); }
                    left.Attach(channel,field);
                    Need(")");
                    break;
                default:
                    if (!variables.Contains(left.Op)) throw left.Error("Неизвестное имя или неверное выражение");
                    left.Value = left.Op;
                    left.Op = "var";
                    break;
            }
            while (Priority(Current.Op) >= min)
            {
                var op = tokens[cursor++];
                left = op.Attach(left,Expression(Priority(op.Op)+1,depth+1));
            }
            return left;
        }
    }
}
