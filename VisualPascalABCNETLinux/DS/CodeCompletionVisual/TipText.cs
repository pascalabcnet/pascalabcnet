// <file>
//     <copyright see="prj:///doc/copyright.txt"/>
//     <license see="prj:///doc/license.txt"/>
//     <owner name="none" email=""/>
//     <version>$Revision: 2561 $</version>
// </file>

using System;
using System.Drawing;

namespace ICSharpCode.TextEditor.Util
{
	class CountTipText: TipText
	{
		float triHeight = 10;
		float triWidth  = 10;
		
		public CountTipText(Graphics graphics, Font font, string text) : base(graphics, font, text)
		{
		}
		
		void DrawTriangle(float x, float y, bool flipped)
		{
			Brush brush = BrushRegistry.GetBrush(Color.FromArgb(192, 192, 192));
			base.Graphics.FillRectangle(brush, new RectangleF(x, y, triHeight, triHeight));
			float triHeight2 = triHeight / 2;
			float triHeight4 = triHeight / 4;
			brush = Brushes.Black;
			if (flipped) {
				base.Graphics.FillPolygon(brush, new PointF[] {
				                          	new PointF(x,                y + triHeight2 - triHeight4),
				                          	new PointF(x + triWidth / 2, y + triHeight2 + triHeight4),
				                          	new PointF(x + triWidth,     y + triHeight2 - triHeight4),
				                          });
				
			} else {
				base.Graphics.FillPolygon(brush, new PointF[] {
				                          	new PointF(x,                y +  triHeight2 + triHeight4),
				                          	new PointF(x + triWidth / 2, y +  triHeight2 - triHeight4),
				                          	new PointF(x + triWidth,     y +  triHeight2 + triHeight4),
				                          });
			}
		}
		
		public Rectangle DrawingRectangle1;
		public Rectangle DrawingRectangle2;
		
		public override void Draw(PointF location)
		{
			if (tipText != null && tipText.Length > 0) {
				base.Draw(new PointF(location.X + triWidth + 4, location.Y));
				DrawingRectangle1 = new Rectangle((int)location.X + 2,
				                                  (int)location.Y + 2,
				                                  (int)(triWidth),
				                                  (int)(triHeight));
				DrawingRectangle2 = new Rectangle((int)(location.X + base.AllocatedSize.Width - triWidth  - 2),
				                                  (int)location.Y + 2,
				                                  (int)(triWidth),
				                                  (int)(triHeight));
				DrawTriangle(location.X + 2, location.Y + 2, false);
				DrawTriangle(location.X + base.AllocatedSize.Width - triWidth  - 2, location.Y + 2, true);
			}
		}
		
		protected override void OnMaximumSizeChanged()
		{
			if (IsTextVisible()) {
				SizeF tipSize = Graphics.MeasureString
					(tipText, tipFont, MaximumSize,
					 GetInternalStringFormat());
				tipSize.Width += triWidth * 2 + 8;
				SetRequiredSize(tipSize);
			} else {
				SetRequiredSize(SizeF.Empty);
			}
		}
		
	}
	
	class TipText: TipSection
	{
		protected StringAlignment horzAlign;
		protected StringAlignment vertAlign;
		protected Color           tipColor;
		public Font            tipFont;
		protected StringFormat    tipFormat;
		protected StringFormat tipHdrFormat;
		public string          tipText;
		public int beg_bold;
		public int len_bold;
		public bool insight_wnd=false;
		public TipText desc1;
		public TipText desc2;
		public TipText desc3;
		public bool is_doc;
		public bool param_name;
		public bool param_desc;
		public bool is_head;
		public bool need_tab;
		
		public TipText(Graphics graphics, Font font, string text):
			base(graphics)
		{
			tipFont = font; tipText = text;
			if (text != null && text.Length > short.MaxValue)
				throw new ArgumentException("TipText: text too long (max. is " + short.MaxValue + " characters)", "text");
			
			Color               = SystemColors.ControlText;
			HorizontalAlignment = StringAlignment.Near;
			VerticalAlignment   = StringAlignment.Near;
		}
		
		public override void Draw(PointF location)
		{
			if (IsTextVisible()) {
				RectangleF drawRectangle = new RectangleF(location, AllocatedSize);
				if (this is CountTipText || is_doc)
				{
					Graphics.DrawString(tipText,tipFont,
				                    BrushRegistry.GetBrush(Color),
				                    drawRectangle,
				                    GetInternalStringFormat());
				}
				else if (is_head)
				{
					using (var boldFont = new Font(tipFont, FontStyle.Bold))
						Graphics.DrawString(tipText, boldFont, BrushRegistry.GetBrush(Color),
							drawRectangle, GetInternalStringFormatForHeader());
				}
				else if (param_name)
				{
					drawRectangle.X += 10;
					drawRectangle.Width = Math.Max(0, drawRectangle.Width - 10);
					using (var boldFont = new Font(tipFont, FontStyle.Bold))
						Graphics.DrawString(tipText, boldFont, BrushRegistry.GetBrush(System.Drawing.Color.Brown),
							drawRectangle, GetInternalStringFormatForHeader());
				}
				else if (need_tab)
				{
					int indent = param_desc ? 20 : 10;
					drawRectangle.X += indent;
					drawRectangle.Width = Math.Max(0, drawRectangle.Width - indent);
					Graphics.DrawString(tipText,tipFont,
				                    BrushRegistry.GetBrush(Color),
				                    drawRectangle,
				                    GetInternalStringFormat());
				}
				else if (len_bold <= 0 || !TryDrawHighlightedText(drawRectangle))
					Graphics.DrawString(tipText, tipFont, BrushRegistry.GetBrush(Color),
						drawRectangle, GetInternalStringFormat());
				
			}
			
		}

		private bool TryDrawHighlightedText(RectangleF bounds)
		{
			using (var boldFont = new Font(tipFont, FontStyle.Bold))
			using (var format = CreateSingleLineFormat())
			{
				SizeF size = MeasureHighlightedText(boldFont, format, out float prefixWidth, out float activeWidth);
				if (size.Width > bounds.Width || size.Height > bounds.Height)
					return false;

				Brush brush = BrushRegistry.GetBrush(Color);
				PointF position = bounds.Location;
				Graphics.DrawString(tipText.Substring(0, beg_bold), tipFont, brush, position, format);
				position.X += prefixWidth;
				Graphics.DrawString(tipText.Substring(beg_bold, len_bold), boldFont, brush, position, format);
				position.X = bounds.X + (prefixWidth + activeWidth);
				Graphics.DrawString(tipText.Substring(beg_bold + len_bold), tipFont, brush, position, format);
				return true;
			}
		}

		private StringFormat CreateSingleLineFormat()
		{
			var format = (StringFormat)GetInternalStringFormat().Clone();
			format.FormatFlags |= StringFormatFlags.NoWrap;
			return format;
		}

		private SizeF MeasureHighlightedText(Font boldFont, StringFormat format,
			out float prefixWidth, out float activeWidth)
		{
			SizeF prefix = Graphics.MeasureString(tipText.Substring(0, beg_bold), tipFont, PointF.Empty, format);
			SizeF active = Graphics.MeasureString(tipText.Substring(beg_bold, len_bold), boldFont, PointF.Empty, format);
			SizeF suffix = Graphics.MeasureString(tipText.Substring(beg_bold + len_bold), tipFont, PointF.Empty, format);
			prefixWidth = prefix.Width;
			activeWidth = active.Width;
			return new SizeF(prefix.Width + active.Width + suffix.Width,
				Math.Max(prefix.Height, Math.Max(active.Height, suffix.Height)));
		}
		
		public StringFormat GetInternalStringFormat()
		{
			if (tipFormat == null) {
				tipFormat = CreateTipStringFormat(horzAlign, vertAlign);
			}
			
			return tipFormat;
		}
		
		public StringFormat GetInternalStringFormatForParameter()
		{
			if (tipFormat == null) {
				tipFormat = CreateTipStringFormatForParameter(horzAlign, vertAlign);
			}
			
			return tipFormat;
		}
		
		public StringFormat GetInternalStringFormatForHeader()
		{
			if (tipHdrFormat == null) {
				tipHdrFormat = CreateTipStringFormatForHeader(horzAlign, vertAlign);
			}
			
			return tipHdrFormat;
		}
		
		protected override void OnMaximumSizeChanged()
		{
			base.OnMaximumSizeChanged();
			
			if (IsTextVisible()) {
				if (len_bold > 0)
				{
					using (var boldFont = new Font(tipFont, FontStyle.Bold))
					using (var format = CreateSingleLineFormat())
					{
						SizeF size = MeasureHighlightedText(boldFont, format, out _, out _);
						if (size.Width <= MaximumSize.Width && size.Height <= MaximumSize.Height)
						{
							SetRequiredSize(size);
							return;
						}
					}
				}

				SizeF tipSize;
				if (need_tab)
				{
					tipSize = Graphics.MeasureString
						(tipText, tipFont, new SizeF(Math.Max(1, MaximumSize.Width - (param_desc ? 20 : 10)), MaximumSize.Height),
					 GetInternalStringFormat());
					tipSize.Width += param_desc ? 20 : 10;
                    
				}
				else
				if (param_name)
				{
					using (var boldFont = new Font(tipFont, FontStyle.Bold))
						tipSize = Graphics.MeasureString(tipText, boldFont,
							new SizeF(Math.Max(1, MaximumSize.Width - 10), MaximumSize.Height), GetInternalStringFormatForHeader());
					tipSize.Width += 10;
				}
				else
				tipSize = Graphics.MeasureString
					(tipText, tipFont, MaximumSize,
					 GetInternalStringFormat());
				SetRequiredSize(tipSize);
			} else {
				SetRequiredSize(SizeF.Empty);
			}
		}
		
		StringFormat CreateTipStringFormatForHeader(StringAlignment horizontalAlignment, StringAlignment verticalAlignment)
		{
			StringFormat format = (StringFormat)StringFormat.GenericDefault.Clone();
			format.FormatFlags = StringFormatFlags.FitBlackBox | StringFormatFlags.MeasureTrailingSpaces;
			// note: Align Near, Line Center seemed to do something before
			
			format.Alignment     = horizontalAlignment;
			format.LineAlignment = verticalAlignment;
			
			return format;
		}
		
		StringFormat CreateTipStringFormatForParameter(StringAlignment horizontalAlignment, StringAlignment verticalAlignment)
		{
			StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone();
			format.FormatFlags = StringFormatFlags.FitBlackBox | StringFormatFlags.MeasureTrailingSpaces;
			// note: Align Near, Line Center seemed to do something before
			
			format.Alignment     = horizontalAlignment;
			format.LineAlignment = verticalAlignment;
			
			return format;
		}
		
		StringFormat CreateTipStringFormat(StringAlignment horizontalAlignment, StringAlignment verticalAlignment)
		{
			StringFormat format = null;
			if (!insight_wnd)
				format = (StringFormat)StringFormat.GenericDefault.Clone();
			else 
				format = (StringFormat)StringFormat.GenericTypographic.Clone();
			format.FormatFlags = StringFormatFlags.FitBlackBox | StringFormatFlags.MeasureTrailingSpaces;
			// note: Align Near, Line Center seemed to do something before
			
			format.Alignment     = horizontalAlignment;
			format.LineAlignment = verticalAlignment;
			
			return format;
		}
		
		protected bool IsTextVisible()
		{
			return tipText != null && tipText.Length > 0;
		}
		
		public Color Color {
			get {
				return tipColor;
			}
			set {
				tipColor = value;
			}
		}
		
		public StringAlignment HorizontalAlignment {
			get {
				return horzAlign;
			}
			set {
				horzAlign = value;
				tipFormat = null;
			}
		}
		
		public StringAlignment VerticalAlignment {
			get {
				return vertAlign;
			}
			set {
				vertAlign = value;
				tipFormat = null;
			}
		}
	}
}
