// <file>
//     <copyright see="prj:///doc/copyright.txt"/>
//     <license see="prj:///doc/license.txt"/>
//     <owner name="none" email=""/>
//     <version>$Revision: 2487 $</version>
// </file>

using System;
using System.Drawing;
using System.Windows.Forms;
using ICSharpCode.TextEditor.Gui.CompletionWindow;
using ICSharpCode.TextEditor.Gui.InsightWindow;

namespace ICSharpCode.TextEditor.Util
{
	internal static class TipPainter
	{
		const int HorizontalBorder = 2;
		const int VerticalBorder = 1;

		public static Size GetTipSize(Control control, Graphics graphics, Font font, string description)
		{
			return GetTipSize(control, graphics, new TipText(graphics, font, description));
		}

		public static Size GetTipSize(Control control, Graphics graphics, TipSection tipData)
		{
			return MeasureTip(tipData, GetWorkingArea(control).Size);
		}

		public static Size DrawTip(Control control, Graphics graphics, Font font, string description)
		{
			return DrawTip(control, graphics, new TipText(graphics, font, description));
		}

		public static Size DrawTip(Control control, Graphics graphics, TipSection tipData)
		{
			var declaration = control as DeclarationWindow;
			var completionWindow = declaration?.CompletionWindow;
			Size tipSize;
			if (completionWindow != null)
			{
				Rectangle screen = Screen.GetWorkingArea(completionWindow.Bounds);
				int descriptionLeft = completionWindow.Right + DeclarationWindow.CompletionGap;
				int descriptionWidth = Math.Max(0, screen.Right - descriptionLeft);
				tipSize = MeasureTip(tipData, new Size(descriptionWidth - 8, screen.Height));
				int y = Math.Max(screen.Top, Math.Min(completionWindow.Top, screen.Bottom - tipSize.Height));
				var bounds = new Rectangle(new Point(descriptionLeft, y), tipSize);
				if (control.Bounds != bounds)
					control.Bounds = bounds;
			}
			else
			{
				Rectangle screen = GetWorkingArea(control);
				tipSize = MeasureTip(tipData, screen.Size);
				// The parameter hint positions itself from the caret when its measured size changes.
				if (!(control is PABCNETInsightWindow))
				{
					int aboveY = declaration?.HoverAnchor?.Y ?? control.Top;
					Rectangle bounds = GetTipBounds(control.Location, aboveY, tipSize, screen);
					if (control.Bounds != bounds)
						control.Bounds = bounds;
				}
			}

			if (!tipSize.IsEmpty)
			{
				graphics.DrawRectangle(SystemPens.WindowFrame, 0, 0, tipSize.Width - 1, tipSize.Height - 1);
				tipData.Draw(new PointF(HorizontalBorder, VerticalBorder));
			}
			return tipSize;
		}

		private static Rectangle GetWorkingArea(Control control)
		{
			if (control is PABCNETInsightWindow insight)
				return Screen.GetWorkingArea(insight.CaretScreenAnchor);
			if (control is DeclarationWindow declaration && declaration.HoverAnchor.HasValue)
				return Screen.GetWorkingArea(declaration.HoverAnchor.Value);
			return Screen.GetWorkingArea(control);
		}

		private static Size MeasureTip(TipSection tipData, Size availableSize)
		{
			var layoutSize = new SizeF(availableSize.Width - HorizontalBorder * 2,
			                           availableSize.Height - VerticalBorder * 2);
			if (layoutSize.Width <= 0 || layoutSize.Height <= 0)
				return Size.Empty;

			tipData.GlobalMaxX = layoutSize.Width;
			tipData.SetMaximumSize(layoutSize);
			SizeF contentSize = tipData.GetRequiredSize();
			tipData.SetAllocatedSize(contentSize);
			return Size.Ceiling(contentSize + new SizeF(HorizontalBorder * 2, VerticalBorder * 2));
		}

		internal static Rectangle GetTipBounds(Point below, int aboveY, Size size, Rectangle screen)
		{
			int x = Math.Max(screen.Left, Math.Min(below.X, screen.Right - size.Width));
			int y = below.Y;
			if (y + size.Height > screen.Bottom)
				y = aboveY - size.Height;
			y = Math.Max(screen.Top, Math.Min(y, screen.Bottom - size.Height));
			return new Rectangle(new Point(x, y), size);
		}
	}
}
