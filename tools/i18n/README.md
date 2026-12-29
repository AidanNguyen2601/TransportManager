# Từ điển tiếng Anh của giao diện web

Giao diện viết bằng tiếng Việt. Khi người dùng chọn English, `wwwroot/ui.js` dịch chữ trên trang theo `src/TransportManager.Web/wwwroot/i18n/en.json`:

- câu khớp đúng từ điển (`exact`);
- mẫu câu có số, tên ở giữa (`patterns`, biểu thức chính quy; `{1}` giữ nguyên nhóm 1, `{t1}` dịch nhóm 1).

Dữ liệu người dùng nhập không có trong từ điển nên giữ nguyên.

## File trong thư mục này

| File | Nội dung |
|---|---|
| `vi.txt`, `en.txt` | Câu tiếng Việt và bản dịch, **cùng số dòng, cùng thứ tự** |
| `extra.tsv` | Câu bổ sung: `tiếng Việt<TAB>English` |
| `patterns.tsv` | Mẫu câu: `biểu thức<TAB>bản dịch`. Mẫu tổng quát để cuối |
| `find-missing.pl` | Tìm câu tiếng Việt trong mã nguồn chưa có trong `en.json` |
| `build-json.pl` | Ghép các file trên thành `en.json` |

## Thêm bản dịch sau khi sửa giao diện

```bash
cd src
# 1. tìm câu chưa dịch
perl ../tools/i18n/find-missing.pl TransportManager.Web/wwwroot/i18n/en.json $(find TransportManager.Web TransportManager.Modules.* -name "*.razor" -o -name "*.cs" | grep -v /obj/)
# 2. thêm vào ../tools/i18n/extra.tsv (tiếng Việt<TAB>English)
# 3. dựng lại en.json
perl ../tools/i18n/build-json.pl ../tools/i18n/vi.txt ../tools/i18n/en.txt ../tools/i18n/extra.tsv ../tools/i18n/patterns.tsv TransportManager.Web/wwwroot/i18n/en.json
```

Test `I18nTests` kiểm tra `en.json` hợp lệ và các mục chính có bản dịch.

## App di động

App dùng cùng từ điển: `lib/i18n_data.dart` sinh từ `en.json` cộng câu riêng của app trong `app-extra.tsv` (gồm mẫu câu có chỗ trống `{0}` dùng với `trf()`).

```bash
perl tools/i18n/build-dart.pl src/TransportManager.Web/wwwroot/i18n/en.json tools/i18n/app-extra.tsv mobile/transport_app/lib/i18n_data.dart
```

Câu tiếng Việt mới trong app viết dạng `tr('...')`; câu có biến chèn giữa viết `trf('Giao đơn {0}', [ma])`. Ngôn ngữ lưu trên máy (SharedPreferences, khoá `lang`).
