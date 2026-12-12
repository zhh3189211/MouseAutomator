using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Execution;

/// <summary>处理器注册表：扩展点。新增动作类型在此注册即可被调度器识别。</summary>
public sealed class HandlerRegistry
{
    private readonly Dictionary<ActionKind, IActionHandler> _handlers = [];

    public void Register(IActionHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlers[handler.Kind] = handler;
    }

    public IActionHandler Get(ActionKind kind)
    {
        if (_handlers.TryGetValue(kind, out var handler))
        {
            return handler;
        }

        throw new InvalidOperationException($"动作类型 {kind} 未注册 Handler");
    }

    public bool Contains(ActionKind kind) => _handlers.ContainsKey(kind);

    /// <summary>创建内置处理器注册表。</summary>
    public static HandlerRegistry CreateDefault()
    {
        var registry = new HandlerRegistry();
        registry.Register(new MoveHandler());
        registry.Register(new DragHandler());
        registry.Register(new ClickHandler());
        registry.Register(new KeyHandler());
        registry.Register(new WheelHandler());
        registry.Register(new DelayHandler());
        return registry;
    }
}
