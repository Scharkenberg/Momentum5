using System;
using Microsoft.UI.Dispatching;

namespace Momentum5.App.Services;

public interface IUiDispatcher
{
	bool HasThreadAccess { get; }

	void Post(Action action);
}

public sealed class DispatcherQueueUiDispatcher(DispatcherQueue queue) : IUiDispatcher
{
	public bool HasThreadAccess => queue.HasThreadAccess;

	public void Post(Action action)
	{
		if (queue.HasThreadAccess)
		{
			action();
		}
		else
		{
			queue.TryEnqueue(() => action());
		}
	}
}
