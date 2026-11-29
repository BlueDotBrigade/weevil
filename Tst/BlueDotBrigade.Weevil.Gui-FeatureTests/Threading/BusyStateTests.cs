namespace BlueDotBrigade.Weevil.Gui.Threading
{
	using System;
	using System.Threading;

	[TestClass]
	public class BusyStateTests
	{
		[TestMethod]
		[WorkItem(1358)]
		public void GivenAnOperation_WhenItEnds_ThenItsCancellationSourceIsDisposedAndItsTokenCanStillBeRead()
		{
			// An operation's CancellationTokenSource was never disposed.
			var busy = new BusyState();
			BusyState.Operation? operation = busy.TryBegin("The test", isShowingProgress: false, isFilterLocked: false, canCancel: true);
			operation.Should().NotBeNull();

			operation!.Dispose();

			CancellationToken token = operation.CancellationToken;
			token.IsCancellationRequested.Should().BeFalse();

			// Only a disposed source refuses its wait handle.
			Action readWaitHandle = () => _ = token.WaitHandle;
			readWaitHandle.Should().Throw<ObjectDisposedException>();
		}
	}
}
