using SharpGen.Runtime;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DirectWrite;
using Vortice.DXGI;
using static Vortice.Direct2D1.D2D1;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DirectComposition.DComp;
using static Vortice.DirectWrite.DWrite;
using AlphaMode = Vortice.DCommon.AlphaMode;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Manages D3D11, DXGI composition swap chain, DirectComposition visual tree,
/// Direct2D device context, and DirectWrite factory bound to a transparent Win32 HWND.
/// </summary>
public sealed class DirectCompHost : IDisposable
{
    private readonly nint _hwnd;
    private int _width;
    private int _height;
    private float _dpiX = 96f;
    private float _dpiY = 96f;
    private bool _disposed;

    private ID3D11Device? _d3dDevice;
    private ID3D11DeviceContext? _d3dContext;
    private IDXGIDevice? _dxgiDevice;
    private IDXGISwapChain1? _swapChain;

    private IDCompositionDevice? _dcompDevice;
    private IDCompositionTarget? _dcompTarget;
    private IDCompositionVisual? _dcompVisual;

    private ID2D1Factory1? _d2dFactory;
    private ID2D1Device? _d2dDevice;
    private ID2D1DeviceContext? _d2dContext;
    private ID2D1Bitmap1? _targetBitmap;
    private IDWriteFactory? _dwriteFactory;

    public int Width => _width;
    public int Height => _height;
    public float DpiScale => _dpiX > 0 ? _dpiX / 96f : 1f;
    public ID2D1DeviceContext Context => _d2dContext ?? throw new ObjectDisposedException(nameof(DirectCompHost));
    public IDWriteFactory DWrite => _dwriteFactory ?? throw new ObjectDisposedException(nameof(DirectCompHost));
    public ID3D11Device D3DDevice => _d3dDevice ?? throw new ObjectDisposedException(nameof(DirectCompHost));
    public ID3D11DeviceContext D3DContext => _d3dContext ?? throw new ObjectDisposedException(nameof(DirectCompHost));
    public IDXGISwapChain1 SwapChain => _swapChain ?? throw new ObjectDisposedException(nameof(DirectCompHost));
    public ID2D1Bitmap1? TargetBitmap => _targetBitmap;
    public float DpiX => _dpiX;
    public float DpiY => _dpiY;

    public event EventHandler? BeforeResize;

    public DirectCompHost(nint hwnd, int width, int height, float dpiScale = 1f)
    {
        _hwnd = hwnd;
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);
        _dpiX = 96f * Math.Max(0.5f, dpiScale);
        _dpiY = _dpiX;

        Initialize();
    }

    private void Initialize()
    {
        var flags = DeviceCreationFlags.BgraSupport;
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1];

        Result hr = D3D11CreateDevice(
            null,
            DriverType.Hardware,
            flags,
            levels,
            out _d3dDevice,
            out _,
            out _d3dContext);

        if (hr.Failure || _d3dDevice is null)
        {
            D3D11CreateDevice(
                null,
                DriverType.Warp,
                flags,
                levels,
                out _d3dDevice,
                out _,
                out _d3dContext).CheckError();
        }

        _dxgiDevice = _d3dDevice!.QueryInterface<IDXGIDevice>();
        using var adapter = _dxgiDevice.GetAdapter();
        using var factory2 = adapter.GetParent<IDXGIFactory2>();

        var swapDesc = new SwapChainDescription1
        {
            Width = (uint)_width,
            Height = (uint)_height,
            Format = Format.B8G8R8A8_UNorm,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = Vortice.DXGI.AlphaMode.Premultiplied
        };

        _swapChain = factory2.CreateSwapChainForComposition(_d3dDevice, swapDesc, null);

        _d2dFactory = D2D1CreateFactory<ID2D1Factory1>();
        _d2dDevice = _d2dFactory.CreateDevice(_dxgiDevice);
        _d2dContext = _d2dDevice.CreateDeviceContext(DeviceContextOptions.None);
        _d2dContext.SetDpi(_dpiX, _dpiY);

        _dwriteFactory = DWriteCreateFactory<IDWriteFactory>();

        _dcompDevice = DCompositionCreateDevice<IDCompositionDevice>(_dxgiDevice);
        _dcompDevice.CreateTargetForHwnd(_hwnd, true, out _dcompTarget).CheckError();
        _dcompVisual = _dcompDevice.CreateVisual();
        _dcompVisual.SetContent(_swapChain);
        _dcompTarget.SetRoot(_dcompVisual);
        _dcompDevice.Commit();

        CreateTargetBitmap();
    }

    private void CreateTargetBitmap()
    {
        if (_swapChain is null || _d2dContext is null)
            return;

        using var backBuffer = _swapChain.GetBuffer<IDXGISurface>(0);
        var props = new BitmapProperties1(
            new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
            _dpiX,
            _dpiY,
            BitmapOptions.Target | BitmapOptions.CannotDraw);

        _targetBitmap = _d2dContext.CreateBitmapFromDxgiSurface(backBuffer, props);
        _d2dContext.Target = _targetBitmap;
    }

    public void Resize(int width, int height, float dpiScale)
    {
        if (_disposed || _swapChain is null || _d2dContext is null)
            return;

        width = Math.Max(1, width);
        height = Math.Max(1, height);
        float nextDpi = 96f * Math.Max(0.5f, dpiScale);

        if (width == _width && height == _height && Math.Abs(nextDpi - _dpiX) < 0.1f)
            return;

        _width = width;
        _height = height;
        _dpiX = nextDpi;
        _dpiY = nextDpi;

        BeforeResize?.Invoke(this, EventArgs.Empty);

        _d2dContext.Target = null;
        _targetBitmap?.Dispose();
        _targetBitmap = null;

        _swapChain.ResizeBuffers(2, (uint)_width, (uint)_height, Format.B8G8R8A8_UNorm, SwapChainFlags.None);
        _d2dContext.SetDpi(_dpiX, _dpiY);
        CreateTargetBitmap();
        _dcompDevice?.Commit();
    }

    public void BeginDraw()
    {
        var ctx = Context;
        ctx.BeginDraw();
        ctx.Clear(new Vortice.Mathematics.Color4(0f, 0f, 0f, 0f));
    }

    public void EndDrawOnly()
    {
        Context.EndDraw();
    }

    public void Present(uint syncInterval = 1)
    {
        _swapChain?.Present(syncInterval, PresentFlags.None);
    }

    public void EndDrawAndPresent(uint syncInterval = 1)
    {
        var ctx = Context;
        ctx.EndDraw();
        _swapChain?.Present(syncInterval, PresentFlags.None);
    }

    public void ClearAndPresentTransparent()
    {
        BeginDraw();
        EndDrawAndPresent(1);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_d2dContext is not null)
            _d2dContext.Target = null;

        _targetBitmap?.Dispose();
        _dwriteFactory?.Dispose();
        _d2dContext?.Dispose();
        _d2dDevice?.Dispose();
        _d2dFactory?.Dispose();

        _dcompVisual?.Dispose();
        _dcompTarget?.Dispose();
        _dcompDevice?.Dispose();

        _swapChain?.Dispose();
        _dxgiDevice?.Dispose();
        _d3dContext?.Dispose();
        _d3dDevice?.Dispose();
    }
}
