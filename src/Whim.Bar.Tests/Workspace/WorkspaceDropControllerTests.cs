using NSubstitute;
using Whim.TestUtils;
using Windows.Win32.Foundation;
using Xunit;

namespace Whim.Bar.Tests;

public class WorkspaceDropControllerTests
{
	private sealed record FakeDropTarget(Guid WorkspaceId, Rectangle<int> Bounds) : IWorkspaceDropTarget
	{
		public bool Contains(IPoint<int> point) => Bounds.ContainsPoint(point);
	}

	[Theory, AutoSubstituteData<StoreCustomization>]
	internal void WindowMove_HoversWorkspace(
		IContext ctx,
		IWindow window,
		List<object> transforms
	)
	{
		// Given
		using WorkspaceDropController sut = new(ctx);
		HWND windowHandle = (HWND)123;
		window.Handle.Returns(windowHandle);
		Guid workspaceId = Guid.NewGuid();
		List<Guid?> hoveredWorkspaceIds = [];
		sut.Register(new FakeDropTarget(workspaceId, new Rectangle<int>() { X = 0, Y = 0, Width = 10, Height = 10 }));
		sut.HoverTargetChanged += (_, e) => hoveredWorkspaceIds.Add(e.HoveredWorkspaceId);

		// When
		sut.HandleWindowMove(windowHandle, new Point<int>() { X = 5, Y = 5 }, isDrop: false);

		// Then
		Assert.Equal(workspaceId, sut.HoveredWorkspaceId);
		Assert.Equal([workspaceId], hoveredWorkspaceIds);
		ctx.NativeManager.Received(1).SetWindowOpacity(windowHandle, Arg.Any<byte>());
		Assert.DoesNotContain(transforms, t => t is MoveWindowToWorkspaceTransform);
	}

	[Theory, AutoSubstituteData<StoreCustomization>]
	internal void WindowMove_ClearsHoverWhenLeavingWorkspace(
		IContext ctx,
		IWindow window,
		List<object> transforms
	)
	{
		// Given
		using WorkspaceDropController sut = new(ctx);
		HWND windowHandle = (HWND)123;
		window.Handle.Returns(windowHandle);
		Guid workspaceId = Guid.NewGuid();
		List<Guid?> hoveredWorkspaceIds = [];
		sut.Register(new FakeDropTarget(workspaceId, new Rectangle<int>() { X = 0, Y = 0, Width = 10, Height = 10 }));
		sut.HoverTargetChanged += (_, e) => hoveredWorkspaceIds.Add(e.HoveredWorkspaceId);
		sut.HandleWindowMove(windowHandle, new Point<int>() { X = 5, Y = 5 }, isDrop: false);

		// When
		sut.HandleWindowMove(windowHandle, new Point<int>() { X = 50, Y = 50 }, isDrop: false);

		// Then
		Assert.Null(sut.HoveredWorkspaceId);
		Assert.Equal([workspaceId, null], hoveredWorkspaceIds);
		ctx.NativeManager.Received(1).ResetWindowOpacity(windowHandle);
		Assert.DoesNotContain(transforms, t => t is MoveWindowToWorkspaceTransform);
	}

	[Theory, AutoSubstituteData<StoreCustomization>]
	internal void WindowMoveEnded_NotDragged(
		IContext ctx,
		MutableRootSector root,
		IWindow window,
		List<object> transforms
	)
	{
		// Given
		using WorkspaceDropController sut = new(ctx);
		window.Handle.Returns((HWND)123);

		// When
		root.WindowSector.QueueEvent(
			new WindowMoveEndedEventArgs() { Window = window, CursorDraggedPoint = null, MovedEdges = null }
		);
		root.DispatchEvents();

		// Then
		Assert.DoesNotContain(transforms, t => t is MoveWindowToWorkspaceTransform);
	}

	[Theory, AutoSubstituteData<StoreCustomization>]
	internal void WindowMoveEnded_ResizingWindow(
		IContext ctx,
		MutableRootSector root,
		IWindow window,
		List<object> transforms
	)
	{
		// Given
		using WorkspaceDropController sut = new(ctx);
		window.Handle.Returns((HWND)123);

		// When
		root.WindowSector.QueueEvent(
			new WindowMoveEndedEventArgs()
			{
				Window = window,
				CursorDraggedPoint = new Point<int>() { X = 5, Y = 5 },
				MovedEdges = Direction.Left,
			}
		);
		root.DispatchEvents();

		// Then
		Assert.DoesNotContain(transforms, t => t is MoveWindowToWorkspaceTransform);
	}

	[Theory, AutoSubstituteData<StoreCustomization>]
	internal void WindowMoveEnded_DroppedOnWorkspace(
		IContext ctx,
		IInternalContext internalCtx,
		MutableRootSector root,
		IWindow window,
		List<object> transforms
	)
	{
		// Given
		using WorkspaceDropController sut = new(ctx);
		HWND windowHandle = (HWND)123;
		window.Handle.Returns(windowHandle);
		Guid workspaceId = Guid.NewGuid();
		Point<int> point = new() { X = 5, Y = 5 };
		sut.Register(new FakeDropTarget(workspaceId, new Rectangle<int>() { X = 0, Y = 0, Width = 10, Height = 10 }));
		_ = internalCtx.CoreNativeManager.IsStaThread();

		// When
		root.WindowSector.QueueEvent(
			new WindowMoveEndedEventArgs() { Window = window, CursorDraggedPoint = point, MovedEdges = null }
		);
		root.DispatchEvents();

		// Then
		Assert.Contains(
			transforms,
			t =>
				t is MoveWindowToWorkspaceTransform move
				&& move.TargetWorkspaceId == workspaceId
				&& move.WindowHandle == windowHandle
		);
		ctx.NativeManager.Received(1).ResetWindowOpacity(windowHandle);
	}
}