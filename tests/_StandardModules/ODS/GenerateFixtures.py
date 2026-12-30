from pathlib import Path
from zipfile import ZipFile, ZIP_STORED, ZIP_DEFLATED
from xml.sax.saxutils import escape
import xml.etree.ElementTree as ET
p=Path(__file__).resolve().parent / 'fixtures'
p.mkdir(exist_ok=True)
O='urn:oasis:names:tc:opendocument:xmlns:office:1.0'; T='urn:oasis:names:tc:opendocument:xmlns:table:1.0'; X='urn:oasis:names:tc:opendocument:xmlns:text:1.0'
M='application/vnd.oasis.opendocument.spreadsheet'
manifest=f'''<?xml version="1.0" encoding="UTF-8"?><manifest:manifest xmlns:manifest="urn:oasis:names:tc:opendocument:xmlns:manifest:1.0" manifest:version="1.2"><manifest:file-entry manifest:full-path="/" manifest:media-type="{M}" manifest:version="1.2"/><manifest:file-entry manifest:full-path="content.xml" manifest:media-type="text/xml"/></manifest:manifest>'''
def doc(body): return f'<?xml version="1.0" encoding="UTF-8"?><o:document-content xmlns:o="{O}" xmlns:t="{T}" xmlns:x="{X}" o:version="1.2"><o:body><o:spreadsheet>{body}</o:spreadsheet></o:body></o:document-content>'
def sheet(name,body): return f'<t:table t:name="{name}">{body}</t:table>'
def row(body,repeat=None): return '<t:table-row'+(f' t:number-rows-repeated="{repeat}"' if repeat is not None else '')+'>'+body+'</t:table-row>'
def cell(value,typ='float',attr='value',extra='',content=''): return f'<t:table-cell o:value-type="{typ}" o:{attr}="{escape(str(value))}" {extra}>{content}</t:table-cell>'
def empty(n=1): return f'<t:table-cell t:number-columns-repeated="{n}"/>'
def string(value): return cell(value,'string','string-value')
def put(name,content=None):
    with ZipFile(p/name,'w') as z:
        z.writestr('mimetype',M,compress_type=ZIP_STORED)
        z.writestr('META-INF/manifest.xml',manifest,compress_type=ZIP_DEFLATED)
        if content is not None: z.writestr('content.xml',content,compress_type=ZIP_DEFLATED)
    if content is not None and name not in ('bad_xml.ods','dtd.ods'): ET.fromstring(content)
# Geometry: empty leading column/row, repeated cells/rows, wrapped rows,
# covered cell, ragged widths, huge empty runs and empty sheets.
put('geometry.ods',doc(sheet('Empty',row(empty(9223372036854775807),9223372036854775807)) + sheet('Data',
    '<t:table-header-rows>'+row(empty(2))+'</t:table-header-rows>' +
    '<t:table-row-group><t:table-rows>'+row(empty()+cell(10,extra='t:number-columns-repeated="2"')+empty()+cell(20),2)+'</t:table-rows></t:table-row-group>'+
    row(empty(5),2)+row(cell(30,extra='t:number-columns-spanned="2"')+'<t:covered-table-cell o:value-type="float" o:value="999"/>'+cell(40)+empty(9223372036854775807))+
    row(empty(9223372036854775807),9223372036854775807))+sheet('Last',row(cell(7)))))
put('types.ods',doc(sheet('Types',row(
    cell('0.25','percentage',content='<x:p>25%</x:p>')+cell('12.5','currency',extra='o:currency="EUR"',content='<x:p>12,50 €</x:p>')+
    cell('1','boolean','boolean-value')+cell('false','boolean','boolean-value')+
    cell('2026-12-07','date','date-value')+cell('PT12H30M','time','time-value')+
    cell('42',extra='t:formula="of:=SUM([.A1:.B1])"',content='<x:p>42</x:p>')+
    '<t:table-cell o:value-type="string"><x:p>Привет<x:s x:c="3"/><x:span>мир</x:span><x:tab/>X<x:line-break/>Y</x:p><x:p>Вторая строка</x:p><o:annotation><x:p>IGNORE</x:p></o:annotation></t:table-cell>'+
    cell('attribute','string','string-value',content='<x:p>display</x:p>')+
    '<t:table-cell o:value-type="string"><x:p>outer</x:p><t:table t:name="Nested">'+row(cell(999))+'</t:table></t:table-cell>'+
    '<t:table-cell t:formula="of:=1+1"/>' + cell(5)))))
put('integers.ods',doc(sheet('Ints',row(''.join(cell(v) for v in ['0','1E3','3.0','-2147483648','2147483647','100e-2','0.000e500','-2.00E+2'])))))
put('reals.ods',doc(sheet('Reals',row(''.join(cell(v) for v in ['0.25','-3.5','1e-3','1E3'])))))
for name,v in [('fraction','3.14'),('overflow','2147483648'),('precision','1.00000000000000000000000000001'),('negative_fraction','-0.01'),('nonfinite','INF'),('nan','NaN'),('real_overflow','1e999')]:
    put(name+'.ods',doc(sheet('Bad',row(cell(1)+cell(v)))))
put('bad_text.ods',doc(sheet('Bad',row(cell(1)+string('abc')))))
put('comma.ods',doc(sheet('Bad',row(cell(1)+string('1,5')))))
put('hole.ods',doc(sheet('Bad',row(cell(1)+empty()+cell(3)))))
put('bad_repeat.ods',doc(sheet('Bad',row(empty(0)))))
put('bad_repeat_negative.ods',doc(sheet('Bad',row(empty(-1)))))
put('bad_row_repeat.ods',doc(sheet('Bad',row(cell(1),0))))
put('too_wide.ods',doc(sheet('Bad',row(empty(9223372036854775807)+cell(1)))))
put('too_tall.ods',doc(sheet('Bad',row(empty(),9223372036854775807)+row(cell(1)))))
put('too_many.ods',doc(sheet('Bad',row(cell(1,extra='t:number-columns-repeated="10000"'),1001))))
put('too_much_text.ods',doc(sheet('Bad',row('<t:table-cell><x:p><x:s x:c="1000001"/></x:p></t:table-cell>'))))
put('duplicate.ods',doc(sheet('Same','')+sheet('Same','')))
put('missing.ods')
put('bad_xml.ods','<broken>')
put('dtd.ods','<!DOCTYPE x [<!ENTITY z "test">]><x>&z;</x>')
(p/'bad_archive.ods').write_bytes(b'Not a ZIP archive')
put('not_spreadsheet.ods',f'<o:document-content xmlns:o="{O}"><o:body><o:text/></o:body></o:document-content>')
# Highly compressed, but the uncompressed size exceeds the configured limit.
with ZipFile(p/'too_large_xml.ods','w',compression=ZIP_DEFLATED) as z:
    with z.open('content.xml','w') as f:
        for i in range(65): f.write(b' '*1048576)
# Validate the archives except the intentionally broken archive.
for f in p.glob('*.ods'):
    if f.name != 'bad_archive.ods':
        with ZipFile(f) as z: assert z.testzip() is None
print(len(list(p.glob('*.ods'))),'fixtures generated')
