// <file>
//     <copyright see="prj:///doc/copyright.txt"/>
//     <license see="prj:///doc/license.txt"/>
//     <owner name="none" email=""/>
//     <version>$Revision: 2487 $</version>
// </file>

using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ICSharpCode.TextEditor.Util
{
	static class TipPainter
	{
		const float HorizontalBorder = 6;
        const float RightPadding = 4;
		const float VerticalBorder   = 4;
		private static SizeF GetMaximumLayoutSize(Control control)
		{
			Form owner = control.FindForm() ?? (control as ICSharpCode.TextEditor.Gui.InsightWindow.PABCNETInsightWindow)?.OwnerForm;
			Rectangle area = Screen.GetWorkingArea((Control)(owner?.Owner ?? owner) ?? control);
			return new SizeF(area.Width - HorizontalBorder * 2 - RightPadding,
				area.Height - VerticalBorder * 2);
		}
		
		//static StringFormat centerTipFormat = CreateTipStringFormat();
		
		public static Size GetTipSize(Control control, Graphics graphics, Font font, string description)
		{
			return GetTipSize(control, graphics, new TipText (graphics, font, description));
		}
		
		public static Size GetTipSize(Control control, Graphics graphics, TipSection tipData)
		{
			Size tipSize = Size.Empty;
			SizeF tipSizeF = SizeF.Empty;
			
			SizeF maxLayoutSize = GetMaximumLayoutSize(control);
			
			if (maxLayoutSize.Width > 0 && maxLayoutSize.Height > 0) {
				/*graphics.TextRenderingHint =
				TextRenderingHint.AntiAliasGridFit;*/
				tipData.GlobalMaxX = maxLayoutSize.Width;
				tipData.SetMaximumSize(maxLayoutSize);
				//if (tipData.LeftOffset > 0) 
				//	control.Left = control.Left - tipData.LeftOffset;
				tipSizeF = tipData.GetRequiredSize();
				tipData.SetAllocatedSize(tipSizeF);
				
				tipSizeF += new SizeF(HorizontalBorder * 2 + RightPadding,
				                      VerticalBorder   * 2);
				tipSize = Size.Ceiling(tipSizeF);
			}
			if (control.ClientSize != tipSize) {
				control.ClientSize = tipSize;
			}
			
			return tipSize;
		}
		
		public static Size DrawTip(Control control, Graphics graphics, Font font, string description)
		{
			return DrawTip(control, graphics, new TipText (graphics, font, description));
		}
		
		public static Size DrawTip(Control control, Graphics graphics, TipSection tipData)
		{
			Size tipSize = Size.Empty;
			SizeF tipSizeF = SizeF.Empty;
			
			SizeF maxLayoutSize = GetMaximumLayoutSize(control);
			if (maxLayoutSize.Width > 0 && maxLayoutSize.Height > 0) {
				/*graphics.TextRenderingHint =
				TextRenderingHint.AntiAliasGridFit;*/
				
				tipData.GlobalMaxX = maxLayoutSize.Width;
				tipData.SetMaximumSize(maxLayoutSize);
				tipSizeF = tipData.GetRequiredSize();
				tipData.SetAllocatedSize(tipSizeF);
				
				tipSizeF += new SizeF(HorizontalBorder * 2 + RightPadding,
				                      VerticalBorder   * 2);
				tipSize = Size.Ceiling(tipSizeF);
			}
			
			
			if (control.ClientSize != tipSize) {
				control.ClientSize = tipSize;
			}
			
			if (tipSize != Size.Empty) {
				RectangleF displayRectangle = new RectangleF
				(HorizontalBorder, VerticalBorder,
				 tipSizeF.Width - HorizontalBorder * 2 - RightPadding,
				 tipSizeF.Height - VerticalBorder * 2);
				
				// DrawRectangle draws from Left to Left + Width. A bug? :-/
                // Native hover tooltips can be larger than the measured layout.
                // Their border is drawn by DeclarationWindow using the native bounds.
                if (control is ICSharpCode.TextEditor.Gui.InsightWindow.PABCNETInsightWindow)
                    graphics.DrawRectangle(Pens.Black, 0, 0,
                        control.ClientSize.Width - 1, control.ClientSize.Height - 1);
				tipData.Draw(new PointF(HorizontalBorder, VerticalBorder));
			}
			return tipSize;
		}
	}
}
