using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace AttoLisp.Tests
{
    public class EnvironmentAndStackTests : EvaluatorTestsBase
    {
        [Theory]
        [InlineData("((lambda (x) (define y 2) (define z 3) (define x 9) (list x y z)) 1)", "(9 2 3)")]
        [InlineData("((lambda (x x) x) 1 2)", "2")]
        [InlineData("((lambda (x) (set! x (+ x 1)) x) 1)", "2")]
        [InlineData("((lambda () 5))", "5")]
        [InlineData("(let ((a 1) (b 2) (c 3) (d 4) (e 5)) (list a b c d e))", "(1 2 3 4 5)")]
        [InlineData("(let ((car cdr)) (car (list 1 2)))", "(2)")]
        public void LocalVariables_BehaveAsBefore(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression).ToString());
        }

        [Fact]
        public void InnerDefines_DoNotLeakBetweenCalls()
        {
            Eval("(define f (x) (if x (define extra 1) extra))");
            Eval("(f t)");
            Assert.Throws<Exception>(() => Eval("(f nil)"));
        }

        [Fact]
        public void Closures_KeepSeparateState()
        {
            Eval("(define counter (n) (lambda () (set! n (+ n 1))))");
            Eval("(define a (counter 0))");
            Eval("(define b (counter 10))");
            Eval("(a)");
            Assert.Equal("(2 11)", Eval("(list (a) (b))").ToString());
        }

        [Fact]
        public void GlobalRedefinition_IsSeenByExistingFunctions()
        {
            Eval("(define g () 1)");
            Eval("(define f () (g))");
            Assert.Equal("1", Eval("(f)").ToString());
            Eval("(define g () 2)");
            Assert.Equal("2", Eval("(f)").ToString());
        }

        [Fact]
        public void SameExpression_InTwoEvaluators_UsesEachOnesGlobals()
        {
            var expr = TestHelper.ParseSource("v").Single();
            var other = new Evaluator();
            Eval("(define v 1)");
            other.Eval(TestHelper.ParseSource("(define v 2)").Single());
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal("1", Evaluator.Eval(expr).ToString());
                Assert.Equal("2", other.Eval(expr).ToString());
            }
        }

        [Fact]
        public void DeepRecursion_IsACatchableError_AndEvaluatorStillWorks()
        {
            Eval("(define deep (n) (+ 1 (deep (+ n 1))))");
            var ex = Assert.Throws<Exception>(() => Eval("(deep 0)"));
            Assert.Contains("Recursion too deep", ex.Message);
            Assert.Equal("3", Eval("(+ 1 2)").ToString());
        }

        [Fact]
        public void DeeplyNestedLists_AreCatchableErrors()
        {
            Eval("(define nest (n acc) (if (= n 0) acc (nest (- n 1) (list acc))))");
            var nested = Eval("(nest 100000 1)");
            Assert.Contains("Recursion too deep", Assert.Throws<Exception>(() => nested.ToString()).Message);

            var source = new string('(', 100000) + new string(')', 100000);
            Assert.Contains("Recursion too deep", Assert.Throws<Exception>(() => TestHelper.ParseSource(source)).Message);
        }
    }
}
