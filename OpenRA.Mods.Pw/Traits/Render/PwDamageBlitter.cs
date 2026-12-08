#region Copyright & License Information
/*
 * Copyright (c) The OpenPW Developers and Contributors
 * This file is part of OpenPW, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */
#endregion
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using OpenRA.Graphics;
using OpenRA.Primitives;

namespace OpenRA.Mods.Pw.Traits.Render
{
	// SPZ offsets reference the top-left pixel from the CHR anchor, with no centering.
	internal sealed record PwDamageRenderable(PwDamageBlitter Blitter, PwBuildingDamageFrames.Frame Frame,
		WPos Pos, int ZOffset, bool Darken, bool IsDecoration = false) : IRenderable, IFinalizedRenderable
	{
		public IRenderable WithZOffset(int newOffset) => this with { ZOffset = newOffset };
		public IRenderable OffsetBy(in WVec offset) => this with { Pos = Pos + offset };
		public IRenderable AsDecoration() => this with { IsDecoration = true };
		public IFinalizedRenderable PrepareRender(WorldRenderer wr) => this;
		public Rectangle ScreenBounds(WorldRenderer wr) => new(wr.ScreenPxPosition(Pos) + Frame.Offset, Frame.Sprite.Bounds.Size);

		public void Render(WorldRenderer wr) { Blitter.Draw(wr.Viewport, ScreenBounds(wr), Frame.Sprite, Darken); }

		public void RenderDebugGeometry(WorldRenderer wr)
		{
			var bounds = ScreenBounds(wr);
			Game.Renderer.RgbaColorRenderer.DrawRect(wr.Viewport.WorldToViewPx(bounds.Location).ToVector3(),
				wr.Viewport.WorldToViewPx(bounds.BottomRight).ToVector3(), 1, Color.Red);
		}
	}

	internal sealed class PwDamageBlitter : IDisposable
	{
		static readonly ConditionalWeakTable<Renderer, IShader> Shaders = new();
		readonly Renderer renderer;
		readonly IShader shader;
		readonly Sheet snapshot = new(SheetType.BGRA, new Size(1, 1));
		readonly IVertexBuffer<RenderPostProcessPassVertex> quad;
		readonly bool highResolution;

		public PwDamageBlitter(Renderer renderer)
		{
			this.renderer = renderer;
			highResolution = Game.Settings.Graphics.HighResolutionWorldRendering;
			shader = Shaders.GetValue(renderer, r => r.CreateShader(new Bindings()));
			quad = renderer.CreateVertexBuffer<RenderPostProcessPassVertex>(
				[new(0, 0), new(1, 0), new(1, 1), new(1, 1), new(0, 1), new(0, 0)], false);
		}

		public void Draw(Viewport viewport, Rectangle bounds, Sprite sprite, bool darken)
		{
			var buffer = renderer.WorldFrameBufferSize;
			var view = viewport.ViewportSize;
			var surface = Size.FromVector(Vector2.Round(renderer.NativeResolution.ToVector2() * renderer.NativeWindowScale));
			// Match OpenRA's world projection for PW's grid (which has no depth buffer).
			var samples = highResolution && renderer.WorldRenderers.Length == 0 &&
				2 * view.Width == surface.Width && 2 * view.Height == surface.Height &&
				surface.Width <= buffer.Width && surface.Height <= buffer.Height ? 2 : 1;
			var scale = (float)samples / renderer.WorldDownscaleFactor;
			var start = (bounds.Location - viewport.TopLeft).ToVector2() * scale;
			var end = start + bounds.Size.ToVector2() * scale;
			var copy = Rectangle.FromLTRB(Math.Max(0, (int)MathF.Floor(start.X)), Math.Max(0, (int)MathF.Floor(start.Y)),
				Math.Min(buffer.Width, (int)MathF.Ceiling(end.X)), Math.Min(buffer.Height, (int)MathF.Ceiling(end.Y)));
			if (copy.Width <= 0 || copy.Height <= 0)
				return;

			// OpenRA's framebuffer copies require power-of-two extents.
			var size = copy.Size.NextPowerOf2();
			copy = new Rectangle(Math.Min(copy.X, buffer.Width - size.Width),
				Math.Min(copy.Y, buffer.Height - size.Height), size.Width, size.Height);
			renderer.Flush();
			var destination = snapshot.GetTexture();
			destination.SetDataFromReadBuffer(copy);
			shader.SetTexture("Destination", destination);
			shader.SetTexture("Frame", sprite.Sheet.GetTexture());
			shader.SetVec("Start", start.X, start.Y);
			shader.SetVec("Extent", end.X - start.X, end.Y - start.Y);
			shader.SetVec("Projection", 2f / buffer.Width, 2f / buffer.Height);
			shader.SetVec("CopyOrigin", copy.X, copy.Y);
			shader.SetVec("FrameOrigin", sprite.Bounds.X, sprite.Bounds.Y);
			shader.SetVec("FrameSize", sprite.Bounds.Width, sprite.Bounds.Height);
			shader.SetBool("Darken", darken);
			shader.PrepareRender();
			renderer.DrawBatch(quad, shader, 0, 6, PrimitiveType.TriangleList);
		}

		public void Dispose()
		{
			snapshot.Dispose();
			quad.Dispose();
		}

		sealed class Bindings : IShaderBindings
		{
			public string VertexShaderName => "pw-damage.vert";
			public string FragmentShaderName => "pw-damage.frag";
			public int Stride => 8;
			public ShaderVertexAttribute[] Attributes { get; } =
				[new("Corner", ShaderVertexAttributeType.Float, 2, 0)];

			public string VertexShaderCode => """
				#version {VERSION}
				in vec2 Corner;
				uniform vec2 Start, Extent, Projection, FrameSize;
				out vec2 FramePosition;
				void main()
				{
					gl_Position = vec4((Start + Corner * Extent) * Projection - 1.0, 0.0, 1.0);
					FramePosition = Corner * FrameSize;
				}
				""";

			// Both blitters operate independently on the original RGB565 channels.
			public string FragmentShaderCode => """
				#version {VERSION}
				#ifdef GL_ES
				precision highp float;
				precision highp int;
				#endif
				uniform sampler2D Destination, Frame;
				uniform vec2 CopyOrigin, FrameOrigin;
				uniform bool Darken;
				in vec2 FramePosition;
				out vec4 fragColor;
				void main()
				{
					vec4 color = texelFetch(Frame, ivec2(FrameOrigin) + ivec2(FramePosition), 0);
					if (color.a == 0.0)
						discard;

					vec3 background = texelFetch(Destination, ivec2(gl_FragCoord.xy) - ivec2(CopyOrigin), 0).rgb;
					ivec3 levels = ivec3(32, 64, 32);
					ivec3 shift = ivec3(3, 2, 3);
					ivec3 source = ivec3(round(color.rgb * 255.0)) >> shift;
					ivec3 dest = ivec3(round(background * 255.0)) >> shift;
					ivec3 result = Darken ? dest * (levels - source) / levels
						: min(levels - 1, max(source, dest * levels / (levels - source)));
					vec3 rendered = vec3(result) / vec3(levels - 1);
					fragColor = vec4(mix(rendered, background, equal(result, dest)), 1.0);
				}
				""";
		}
	}
}
