using Xunit;

namespace AttoLisp.Tests
{
    public class ListSharingTests : EvaluatorTestsBase
    {
        [Theory]
        [InlineData("(let ((xs (list 1 2 3))) (list (cons 0 xs) (cdr xs) xs))", "((0 1 2 3) (2 3) (1 2 3))")]
        [InlineData("(cons 9 (cdr (cons 0 (cdr (list 1 2 3)))))", "(9 2 3)")]
        [InlineData("(cdr (cdr (cons 0 (list 1))))", "()")]
        [InlineData("(cdr (list))", "nil")]
        [InlineData("(car (cdr (list 1 nil)))", "nil")]
        [InlineData("(length (cons 0 (cdr (list 1 2 3))))", "3")]
        [InlineData("(cons 1 2)", "(1 2)")]
        public void Lists_ShareStructure_WithoutChangingResults(string expression, string expected)
        {
            Assert.Equal(expected, Eval(expression).ToString());
        }

        [Fact]
        public void Nth_IsCorrect_AcrossSharedStructureAndRepeatedLookups()
        {
            // cons cells -> tail of an array-backed list
            var list = (LispList)Eval("(cons 0 (cons 1 (cdr (list 99 2 3 4))))");
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < 5; i++)
                    Assert.Equal(i.ToString(), list.ElementAt(i).ToString());
            Assert.Equal("(1 2 3 4)", list.Rest.ToString());
            Assert.Equal("3", list.Rest.Rest.ElementAt(1).ToString());
        }

        [Fact]
        public void Cdr_And_Cons_DoNotCopy()
        {
            var xs = (LispList)Eval("(define xs (list 1 2 3))");
            Assert.Same(xs, ((LispList)Eval("(cons 0 xs)")).Rest);
            Assert.Same(Eval("(cdr xs)"), Eval("(cdr xs)"));
        }

        [Fact]
        public void Cond_TestOnlyClause_EvaluatesTestOnce()
        {
            Eval("(define n 0)");
            Assert.Equal("1", Eval("(cond (nil 5) ((set! n (+ n 1))))").ToString());
            Assert.Equal("1", Eval("n").ToString());
        }
    }
}
