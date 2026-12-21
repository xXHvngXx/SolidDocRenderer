# SolidDocRenderer — Checkpoint: Test SolidWorks trên máy thùng

## Trạng thái hiện tại (Build: 0 Errors)
- Đã hoàn thành:
  - Giao diện WPF/.NET 8 (`Viewport3DX` SharpDX + khung bản vẽ PiP + bảng thông số).
  - Nạp mô hình `.STL` (Binary/ASCII), tự căn tâm & chuẩn hóa tỉ lệ (`ModelLoaderService`).
  - Đọc bản vẽ `.PDF` vector bằng `Docnet.Core` kèm bóc tách thông số (`PdfDrawingService`).
  - Cầu nối SolidWorks Late Binding COM (`SolidWorksBridgeService.ConvertWithMetadata`):
    - Không cần cài SolidWorks khi dev/build trên laptop.
    - Tự xuất cặp `.stl` + `.metadata.json` (chứa Feature Tree + tọa độ `PosX, PosY, PosZ`).
  - Tự động hiển thị & bám điểm neo `NatGeoCalloutManager` bằng tọa độ thật `Anchor3D` (snap vào lưới 3D), đã fix lỗi `Math.Clamp` và `FieldOfView`.

## Các bước test khi clone về máy thùng (có SolidWorks)
1. Clone repo:
   ```powershell
   git clone [https://github.com/xXHvngXx/SolidDocRenderer.git](https://github.com/xXHvngXx/SolidDocRenderer.git)
   cd SolidDocRenderer
