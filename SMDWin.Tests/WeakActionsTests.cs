using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // The handler list behind ThemeManager.ThemeChanged / UiActivity.Changed (weak for controls, normal for the rest).
    public class WeakActionsTests
    {
        private int _calls;
        private void OnIt() => _calls++;

        [Fact]
        public void AddInvokeRemove()
        {
            var w = new WeakActions();
            w.Add(OnIt);
            w.Add(OnIt);
            w.Invoke();
            Assert.Equal(2, _calls);
            w.Remove(OnIt);
            w.Invoke();
            Assert.Equal(3, _calls);
            Assert.Equal(1, w.Count);
        }

        [Fact]
        public void OneThrowingHandlerDoesNotStopTheRest()
        {
            var w = new WeakActions();
            int n = 0;
            w.Add(() => throw new System.InvalidOperationException());
            w.Add(() => n++);
            w.Invoke();
            Assert.Equal(1, n);
        }
    }
}
