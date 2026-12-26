using Microsoft.Win32.SafeHandles;
using Valve.VR;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace VRPhoneScreenOverlay.SteamVR;

// Owned by the single video submitter. Three slots; never overwrite the last displayed
// image or wait for a busy slot. A separate fence orders each producer's timeline.
internal sealed class D3D12OverlayBridge : IDisposable
{
    private readonly ID3D11Device5 _device11 = null!;
    private readonly ID3D11DeviceContext4 _context = null!;
    private readonly ID3D12Device _device = null!;
    private readonly ID3D12CommandQueue _queue = null!;
    private readonly ID3D12Fence _ready = null!;
    private readonly ID3D11Fence _ready11 = null!;
    private readonly ID3D12Fence _finished = null!;
    private readonly Slot?[] _slots = new Slot?[3];
    private ulong _sequence;
    private ulong _lastSignal;
    private Slot? _current;

    internal static ulong CheckCompletion(ulong completed) => completed == ulong.MaxValue
        ? throw new OpenVrOverlayException("OPENVR_DX12_DEVICE_REMOVED", "显卡连接已重置，请重新打开手机浮窗")
        : completed;

    internal bool HasPendingWork => _lastSignal != 0 && _finished.CompletedValue < _lastSignal;

    internal D3D12OverlayBridge(ID3D11Device source)
    {
        try
        {
            _device11 = source.QueryInterface<ID3D11Device5>();
            _context = source.ImmediateContext.QueryInterface<ID3D11DeviceContext4>();
            using IDXGIDevice dxgi = source.QueryInterface<IDXGIDevice>();
            using IDXGIAdapter adapter = dxgi.GetAdapter();
            _device = D3D12.D3D12CreateDevice<ID3D12Device>(adapter, FeatureLevel.Level_11_0);
            _queue = _device.CreateCommandQueue(CommandListType.Direct);
            _finished = _device.CreateFence(0);
            _ready = _device.CreateFence(0, Vortice.Direct3D12.FenceFlags.Shared);
            using SafeFileHandle shared = Share(_device, _ready);
            _ready11 = _device11.OpenSharedFence<ID3D11Fence>(shared.DangerousGetHandle());
        }
        catch { Dispose(); throw; }
    }

    internal unsafe bool Submit(ID3D11Texture2D source, Func<Texture_t, EVROverlayError> submit)
    {
        var description = source.Description;
        ulong completed = CheckCompletion(_finished.CompletedValue);
        for (int index = 0; index < _slots.Length; index++)
        {
            Slot? slot = _slots[index];
            if (slot is not null && (slot == _current || slot.Completion > completed)) { continue; }
            if (slot is null || slot.Width != description.Width || slot.Height != description.Height)
            {
                slot?.Dispose();
                _slots[index] = null;
                slot = new Slot(_device, _device11, description.Width, description.Height);
                _slots[index] = slot;
            }

            ulong sequence = ++_sequence;
            _context.CopyResource(slot.Output11, source);
            _context.Signal(_ready11, sequence);
            _context.Flush();
            _queue.Wait(_ready, sequence).CheckError();
            _queue.ExecuteCommandList(slot.Prepare);
            D3D12TextureData_t data = new() { m_pResource = slot.Output.NativePointer, m_pCommandQueue = _queue.NativePointer };
            try
            {
                Texture_t texture = new() { handle = (nint)(&data), eType = ETextureType.DirectX12, eColorSpace = EColorSpace.Auto };
                EVROverlayError error = submit(texture);
                if (error != EVROverlayError.None)
                { throw new OpenVrOverlayException("OPENVR_DX12_SUBMIT_FAILED", $"SteamVR 拒绝 DX12 纹理（{error}）"); }
                _current = slot;
            }
            finally
            {
                _queue.Signal(_finished, sequence).CheckError();
                slot.Completion = sequence;
                _lastSignal = sequence;
            }
            return true;
        }
        return false;
    }

    public void Dispose()
    {
        // Retirement runs on the video owner, outside the input/visibility gate.
        if (HasPendingWork)
        { _finished.SetEventOnCompletion(_lastSignal, IntPtr.Zero).CheckError(); }
        foreach (Slot? slot in _slots) { slot?.Dispose(); }
        _ready11?.Dispose();
        _ready?.Dispose();
        _finished?.Dispose();
        _queue?.Dispose();
        _device?.Dispose();
        _context?.Dispose();
        _device11?.Dispose();
    }

    // The native API accepts NULL for an unnamed NT handle; Vortice 3.8.3 annotates name as non-null.
    private static SafeFileHandle Share(ID3D12Device device, ID3D12DeviceChild resource) =>
        new(device.CreateSharedHandle(resource, null, null!), ownsHandle: true);

    private sealed class Slot : IDisposable
    {
        internal uint Width { get; }
        internal uint Height { get; }
        internal ulong Completion { get; set; }
        internal ID3D12Resource Output { get; } = null!;
        internal ID3D11Texture2D Output11 { get; } = null!;
        internal ID3D12GraphicsCommandList Prepare { get; } = null!;
        private readonly ID3D12CommandAllocator _allocator = null!;

        internal Slot(ID3D12Device device, ID3D11Device5 device11, uint width, uint height)
        {
            Width = width;
            Height = height;
            try
            {
                var description = ResourceDescription.Texture2D(Format.R8G8B8A8_UNorm, width, height, 1, 1,
                    flags: ResourceFlags.AllowSimultaneousAccess | ResourceFlags.AllowRenderTarget);
                Output = device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.Shared,
                    description, ResourceStates.Common);
                using SafeFileHandle shared = Share(device, Output);
                Output11 = device11.OpenSharedResource1<ID3D11Texture2D>(shared.DangerousGetHandle());
                _allocator = device.CreateCommandAllocator(CommandListType.Direct);
                Prepare = device.CreateCommandList<ID3D12GraphicsCommandList>(CommandListType.Direct, _allocator);
                Prepare.ResourceBarrierTransition(Output, ResourceStates.Common, ResourceStates.PixelShaderResource);
                Prepare.Close();
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            Prepare?.Dispose();
            _allocator?.Dispose();
            Output11?.Dispose();
            Output?.Dispose();
        }
    }
}
