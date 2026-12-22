using System.Collections.Generic;
using System.Numerics;
using Xunit;

namespace AttoLisp.Tests
{
    public class TailCallTests : EvaluatorTestsBase
    {
        [Theory]
        [InlineData("(define lp (n) (if (= n 0) 7 (lp (- n 1))))")]
        [InlineData("(define lp (n) (cond ((= n 0) 7) (else (lp (- n 1)))))")]
        [InlineData("(define lp (n) (or (and (= n 0) 7) (lp (- n 1))))")]
        [InlineData("(define lp (n) (if (= n 0) 7 (and t (lp (- n 1)))))")]
        [InlineData("(define lp (n) (if (= n 0) 7 (let ((m (- n 1))) (lp m))))")]
        [InlineData("(define lp (n) (if (= n 0) 7 (let* ((m (- n 1))) (lp m))))")]
        [InlineData("(define lp (n) (if (= n 0) 7 (letrec ((m (- n 1))) (lp m))))")]
        [InlineData("(define lp (lambda (n) n (if (= n 0) 7 (lp (- n 1)))))")]
        public void DeepTailCalls_DoNotOverflow(string definition)
        {
            Eval(definition);
            Assert.Equal("7", Eval("(lp 50000)").ToString());
        }

        [Fact]
        public void MutualTailCalls_DoNotOverflow()
        {
            Eval("(define ev (n) (if (= n 0) t (od (- n 1))))");
            Eval("(define od (n) (if (= n 0) nil (ev (- n 1))))");
            Assert.Equal("t", Eval("(ev 50000)").ToString());
        }

        [Theory]
        [InlineData("(and t (< 2 1))")]
        [InlineData("(or nil (< 2 1))")]
        public void AndOr_FalsyTailValue_IsNil(string expression)
        {
            Assert.Same(LispNil.Instance, Eval(expression));
        }

        [Fact]
        public void Closure_CanBeInvokedFromNativeCode()
        {
            var fn = (LispFunction)Eval("(lambda (x) (* x x))");
            var result = fn.Implementation(new List<LispValue> { new LispInteger(new BigInteger(5)) });
            Assert.Equal("25", result.ToString());
        }

        [Theory]
        [InlineData("(length (range 1 3000))", "3000")]
        [InlineData("(length (map (lambda (x) x) (range 1 3000)))", "3000")]
        [InlineData("(length (filter (lambda (x) (> x 1)) (range 1 3000)))", "2999")]
        [InlineData("(length (merge (range 1 3000) (list 1)))", "3001")]
        public void ListFunctions_HandleLongLists(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression).ToString());
        }

        [Theory]
        [InlineData("(length (list nil 1 nil))", "3")]
        [InlineData("(reverse (list 1 nil 3))", "(3 nil 1)")]
        [InlineData("(merge (list nil 1) (list 2))", "(nil 1 2)")]
        [InlineData("(map (lambda (x) x) (list 1 nil 3))", "(1 nil 3)")]
        [InlineData("(filter (lambda (x) t) (list nil 3))", "(nil 3)")]
        [InlineData("(empty? (list nil))", "nil")]
        [InlineData("(length nil)", "0")]
        public void ListFunctions_KeepNilElements(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression).ToString());
        }
    }
}
