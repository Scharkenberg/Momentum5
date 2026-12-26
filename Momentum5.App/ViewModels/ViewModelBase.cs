using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Momentum5.App.Services;
using Momentum5.Core.Settings;

namespace Momentum5.App.ViewModels;

/// <summary>OnStateChanged runs on the UI thread.</summary>
public abstract class ViewModelBase : ObservableObject, IDisposable
{
	private readonly IHeadsetState _state;
	private readonly UiCoalescer _coalescer;
	private bool _disposed;

	protected ViewModelBase(IHeadsetState state, IUiDispatcher ui)
	{
		_state = state;
		Ui = ui;
		_coalescer = new UiCoalescer(ui, Sync);
		_state.Changed += OnChanged;
	}

	protected IUiDispatcher Ui { get; }

	protected void Sync()
	{
		if (!_disposed)
		{
			OnStateChanged(_state.Current);
		}
	}

	protected abstract void OnStateChanged(HeadsetSnapshot snapshot);

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_state.Changed -= OnChanged;
		OnDisposed();
		GC.SuppressFinalize(this);
	}

	protected virtual void OnDisposed()
	{
	}

	private void OnChanged(object? sender, HeadsetSnapshot snapshot) => _coalescer.Request();
}
