using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using SharpGen.Runtime;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DCommon.AlphaMode;
using Blend = Vortice.Direct3D11.Blend;
using BlendDescription = Vortice.Direct3D11.BlendDescription;
using BlendOperation = Vortice.Direct3D11.BlendOperation;
using FillMode = Vortice.Direct3D11.FillMode;
using Filter = Vortice.Direct3D11.Filter;
using PixelFormat = Vortice.DCommon.PixelFormat;

namespace MDim.Overlay.Rendering;

/// <summary>
/// Offscreen Direct2D lyrics/objects layer processed through a custom HLSL fisheye pixel shader:
/// barrel distortion (center stays sharp and nearly undistorted), radial chromatic aberration
/// (strictly clamped to max 3 px), subtle edge blur, and gentle vignette.
/// Composites premultiplied alpha over the swap chain so edge glow and desktop stay untouched.
/// </summary>
public sealed class FisheyePostProcess : IDisposable
{
    private const string VertexShaderSource = """
        struct VSOut {
            float4 pos : SV_POSITION;
            float2 uv  : TEXCOORD0;
        };

        VSOut main(uint id : SV_VertexID) {
            VSOut o;
            o.uv  = float2((id << 1) & 2, id & 2);
            o.pos = float4(o.uv * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
            return o;
        }
        """;

    private const string PixelShaderSource = """
        cbuffer FisheyeParams : register(b0) {
            float2 uCenter;
            float2 uInvRes;
            float  uStrength;
            float  uAspect;
            float  uPad0;
            float  uPad1;
        };

        Texture2D uLayer : register(t0);
        SamplerState uSamp : register(s0);

        float4 SampleClamped(float2 uv) {
            if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                return float4(0.0, 0.0, 0.0, 0.0);
            return uLayer.SampleLevel(uSamp, uv, 0.0);
        }

        float4 main(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_TARGET {
            float2 delta = uv - uCenter;
            float2 aspectDelta = float2(delta.x * uAspect, delta.y);
            float r2 = dot(aspectDelta, aspectDelta);
            float r = sqrt(max(r2, 1e-6));

            // Keep the active word near the center sharp and readable with almost zero distortion.
            float lensMask = smoothstep(0.10, 0.72, r);
            float k = uStrength * 0.58;
            float distort = 1.0 + k * r2 * lensMask;
            float2 baseUv = uCenter + delta * distort;

            // Radial chromatic aberration strictly clamped to max 3 px.
            float2 dir = r > 1e-5 ? (delta / r) : float2(0.0, 0.0);
            float caPx = min(3.0, uStrength * lensMask * 3.0);
            float2 caUv = dir * (caPx * uInvRes);

            float4 cC = SampleClamped(baseUv);
            float4 cR = SampleClamped(baseUv + caUv);
            float4 cB = SampleClamped(baseUv - caUv);

            // Slight edge-only blur (0 blur near center).
            float blurMask = smoothstep(0.30, 0.92, r) * uStrength;
            float2 blurOff = uInvRes * (1.8 * blurMask);
            float4 bSum = cC * 0.52
                        + SampleClamped(baseUv + float2( blurOff.x,  0.0)) * 0.12
                        + SampleClamped(baseUv + float2(-blurOff.x,  0.0)) * 0.12
                        + SampleClamped(baseUv + float2( 0.0,  blurOff.y)) * 0.12
                        + SampleClamped(baseUv + float2( 0.0, -blurOff.y)) * 0.12;

            float3 col = lerp(float3(cR.r, cC.g, cB.b), bSum.rgb, blurMask * 0.75);
            float alpha = lerp(max(cC.a, max(cR.a, cB.a) * 0.85), bSum.a, blurMask * 0.75);

            // Subtle lens vignette applied strictly to the lyrics/objects layer.
            float vig = 1.0 - smoothstep(0.45, 1.12, r) * (0.28 * uStrength);
            col *= vig;
            alpha *= vig;

            return float4(col, alpha);
        }
        """;

    [StructLayout(LayoutKind.Sequential)]
    private struct ShaderParams
    {
        public Vector2 Center;
        public Vector2 InvRes;
        public float Strength;
        public float Aspect;
        public float Pad0;
        public float Pad1;
    }

    [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(
        [In] byte[] pSrcData,
        nuint srcDataSize,
        string? pSourceName,
        nint pDefines,
        nint pInclude,
        string pEntrypoint,
        string pTarget,
        uint flags1,
        uint flags2,
        out nint ppCode,
        out nint ppErrorMsgs);

    [DllImport("kernel32.dll")]
    private static extern nint RtlZeroMemory(nint dst, nuint length);

    private readonly DirectCompHost _host;
    private ID3D11VertexShader? _vs;
    private ID3D11PixelShader? _ps;
    private ID3D11Buffer? _cbuffer;
    private ID3D11SamplerState? _sampler;
    private ID3D11BlendState? _blendState;
    private ID3D11RasterizerState? _rasterState;

    private ID3D11Texture2D? _layerTex;
    private ID3D11ShaderResourceView? _layerSrv;
    private ID2D1Bitmap1? _layerBitmap;
    private ID3D11RenderTargetView? _backBufferRtv;

    private int _resW;
    private int _resH;
    private float _resDpi;
    private bool _shaderReady;
    private bool _disposed;

    public ID2D1Bitmap1? LayerBitmap => _layerBitmap;
    public bool IsReady => _shaderReady && _layerBitmap is not null;

    public FisheyePostProcess(DirectCompHost host)
    {
        _host = host;
        _host.BeforeResize += OnBeforeResize;
        InitPipeline();
    }

    private void InitPipeline()
    {
        try
        {
            byte[] vsBytes = CompileHlsl(VertexShaderSource, "main", "vs_4_0");
            byte[] psBytes = CompileHlsl(PixelShaderSource, "main", "ps_4_0");

            _vs = _host.D3DDevice.CreateVertexShader(vsBytes);
            _ps = _host.D3DDevice.CreatePixelShader(psBytes);

            _cbuffer = _host.D3DDevice.CreateBuffer(new BufferDescription(
                (uint)Marshal.SizeOf<ShaderParams>(),
                BindFlags.ConstantBuffer,
                ResourceUsage.Dynamic,
                CpuAccessFlags.Write));

            _sampler = _host.D3DDevice.CreateSamplerState(new SamplerDescription
            {
                Filter = Filter.MinMagMipLinear,
                AddressU = TextureAddressMode.Clamp,
                AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp
            });

            var blendDesc = new BlendDescription();
            blendDesc.RenderTarget[0] = new RenderTargetBlendDescription
            {
                BlendEnable = true,
                SourceBlend = Blend.One,
                DestinationBlend = Blend.InverseSourceAlpha,
                BlendOperation = BlendOperation.Add,
                SourceBlendAlpha = Blend.One,
                DestinationBlendAlpha = Blend.InverseSourceAlpha,
                BlendOperationAlpha = BlendOperation.Add,
                RenderTargetWriteMask = ColorWriteEnable.All
            };
            _blendState = _host.D3DDevice.CreateBlendState(blendDesc);

            _rasterState = _host.D3DDevice.CreateRasterizerState(new RasterizerDescription
            {
                FillMode = FillMode.Solid,
                CullMode = CullMode.None,
                DepthClipEnable = false
            });

            _shaderReady = true;
        }
        catch
        {
            _shaderReady = false;
        }
    }

    public bool EnsureTargets()
    {
        if (!_shaderReady || _disposed)
            return false;

        int w = _host.Width;
        int h = _host.Height;
        float dpi = _host.DpiX;

        if (_layerBitmap is not null && _backBufferRtv is not null && w == _resW && h == _resH && Math.Abs(dpi - _resDpi) < 0.1f)
            return true;

        ReleaseTargets();
        _resW = w;
        _resH = h;
        _resDpi = dpi;

        try
        {
            var texDesc = new Texture2DDescription
            {
                Width = (uint)w,
                Height = (uint)h,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
            };

            _layerTex = _host.D3DDevice.CreateTexture2D(texDesc);
            _layerSrv = _host.D3DDevice.CreateShaderResourceView(_layerTex);

            using var surf = _layerTex.QueryInterface<IDXGISurface>();
            _layerBitmap = _host.Context.CreateBitmapFromDxgiSurface(
                surf,
                new BitmapProperties1(
                    new PixelFormat(Format.B8G8R8A8_UNorm, AlphaMode.Premultiplied),
                    dpi,
                    dpi,
                    BitmapOptions.Target | BitmapOptions.CannotDraw));

            using var backBuf = _host.SwapChain.GetBuffer<ID3D11Texture2D>(0);
            _backBufferRtv = _host.D3DDevice.CreateRenderTargetView(backBuf);
            return true;
        }
        catch
        {
            ReleaseTargets();
            return false;
        }
    }

    public void CompositeOntoBackBuffer(float centerU, float centerV, float strength)
    {
        if (!IsReady || _backBufferRtv is null || _layerSrv is null || _cbuffer is null ||
            _vs is null || _ps is null || _sampler is null || _blendState is null || _rasterState is null)
            return;

        var ctx = _host.D3DContext;
        var p = new ShaderParams
        {
            Center = new Vector2(Math.Clamp(centerU, 0.1f, 0.9f), Math.Clamp(centerV, 0.1f, 0.9f)),
            InvRes = new Vector2(1f / Math.Max(1, _resW), 1f / Math.Max(1, _resH)),
            Strength = Math.Clamp(strength, 0f, 1.0f),
            Aspect = _resW / (float)Math.Max(1, _resH)
        };

        var mapped = ctx.Map(_cbuffer, 0, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        try
        {
            Marshal.StructureToPtr(p, mapped.DataPointer, fDeleteOld: false);
        }
        finally
        {
            ctx.Unmap(_cbuffer, 0);
        }

        ctx.OMSetRenderTargets(_backBufferRtv);
        ctx.OMSetBlendState(_blendState);
        ctx.RSSetState(_rasterState);
        ctx.RSSetViewport(0f, 0f, _resW, _resH);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.IASetInputLayout(null);
        ctx.VSSetShader(_vs);
        ctx.PSSetShader(_ps);
        ctx.PSSetConstantBuffer(0, _cbuffer);
        ctx.PSSetShaderResource(0, _layerSrv);
        ctx.PSSetSampler(0, _sampler);
        ctx.Draw(3, 0);

        // Unbind SRV and RTV so Direct2D can cleanly render into _layerTex next frame.
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets(0, Array.Empty<ID3D11RenderTargetView>());
    }

    private static byte[] CompileHlsl(string source, string entryPoint, string target)
    {
        byte[] srcBytes = Encoding.UTF8.GetBytes(source);
        const uint D3DCOMPILE_OPTIMIZATION_LEVEL3 = 1 << 15;
        int hr = D3DCompile(srcBytes, (nuint)srcBytes.Length, null, nint.Zero, nint.Zero,
            entryPoint, target, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, out nint codeBlob, out nint errBlob);

        try
        {
            if (hr < 0 || codeBlob == nint.Zero)
            {
                string msg = "D3DCompile failed";
                if (errBlob != nint.Zero)
                {
                    using var err = new ComObject(errBlob);
                    errBlob = nint.Zero;
                    var ptr = GetBlobPointer(err.NativePointer);
                    var len = GetBlobSize(err.NativePointer);
                    if (ptr != nint.Zero && len > 0)
                        msg = Marshal.PtrToStringAnsi(ptr, (int)len) ?? msg;
                }
                throw new InvalidOperationException(msg);
            }

            nint bufPtr = GetBlobPointer(codeBlob);
            nuint bufSize = GetBlobSize(codeBlob);
            byte[] bytecode = new byte[(int)bufSize];
            Marshal.Copy(bufPtr, bytecode, 0, bytecode.Length);
            return bytecode;
        }
        finally
        {
            if (codeBlob != nint.Zero) Marshal.Release(codeBlob);
            if (errBlob != nint.Zero) Marshal.Release(errBlob);
        }
    }

    // ID3DBlob vtable: 0=QI, 1=AddRef, 2=Release, 3=GetBufferPointer, 4=GetBufferSize
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate nint GetBufferPointerDelegate(nint thisPtr);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate nuint GetBufferSizeDelegate(nint thisPtr);

    private static nint GetBlobPointer(nint blob)
    {
        nint vtbl = Marshal.ReadIntPtr(blob);
        nint fnPtr = Marshal.ReadIntPtr(vtbl, 3 * nint.Size);
        return Marshal.GetDelegateForFunctionPointer<GetBufferPointerDelegate>(fnPtr)(blob);
    }

    private static nuint GetBlobSize(nint blob)
    {
        nint vtbl = Marshal.ReadIntPtr(blob);
        nint fnPtr = Marshal.ReadIntPtr(vtbl, 4 * nint.Size);
        return Marshal.GetDelegateForFunctionPointer<GetBufferSizeDelegate>(fnPtr)(blob);
    }

    private void OnBeforeResize(object? sender, EventArgs e) => ReleaseTargets();

    private void ReleaseTargets()
    {
        _backBufferRtv?.Dispose();
        _layerBitmap?.Dispose();
        _layerSrv?.Dispose();
        _layerTex?.Dispose();
        _backBufferRtv = null;
        _layerBitmap = null;
        _layerSrv = null;
        _layerTex = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _host.BeforeResize -= OnBeforeResize;
        ReleaseTargets();
        _rasterState?.Dispose();
        _blendState?.Dispose();
        _sampler?.Dispose();
        _cbuffer?.Dispose();
        _ps?.Dispose();
        _vs?.Dispose();
    }
}
