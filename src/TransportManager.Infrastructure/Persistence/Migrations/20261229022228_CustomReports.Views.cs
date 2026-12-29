namespace TransportManager.Infrastructure.Persistence.Migrations;

/// <summary>
/// Bộ dữ liệu cho báo cáo động: view trong schema report, cột tiếng Việt không dấu, giá trị liệt kê đã đổi sang chữ.
/// Role qlvc_report (không đăng nhập được) chỉ có quyền SELECT trên schema report.
/// </summary>
public partial class _20261229022228_CustomReports
{
    private const string ViewsSql = """
CREATE SCHEMA IF NOT EXISTS report;

CREATE OR REPLACE FUNCTION report.gio_vn(t timestamptz) RETURNS timestamp LANGUAGE sql IMMUTABLE AS $f$ SELECT (t AT TIME ZONE 'UTC') + interval '7 hours' $f$;
CREATE OR REPLACE FUNCTION report.ngay_vn(t timestamptz) RETURNS date LANGUAGE sql IMMUTABLE AS $f$ SELECT ((t AT TIME ZONE 'UTC') + interval '7 hours')::date $f$;
CREATE OR REPLACE FUNCTION report.hom_nay() RETURNS date LANGUAGE sql STABLE AS $f$ SELECT ((now() AT TIME ZONE 'UTC') + interval '7 hours')::date $f$;
CREATE OR REPLACE FUNCTION report.phuong_thuc(m int) RETURNS text LANGUAGE sql IMMUTABLE AS $f$
  SELECT CASE m WHEN 0 THEN 'Nguyên chuyến (FTL)' WHEN 1 THEN 'Hàng ghép (LTL)' WHEN 2 THEN 'Biển FCL' WHEN 3 THEN 'Biển LCL' WHEN 4 THEN 'Hàng không' WHEN 5 THEN 'Bộ qua biên giới' ELSE 'Phát nhanh quốc tế' END $f$;
CREATE OR REPLACE FUNCTION report.chieu_hang(d int) RETURNS text LANGUAGE sql IMMUTABLE AS $f$ SELECT CASE d WHEN 0 THEN 'Trong nước' WHEN 1 THEN 'Xuất khẩu' ELSE 'Nhập khẩu' END $f$;

CREATE OR REPLACE VIEW report.don_hang AS
SELECT o.code AS so_don, report.ngay_vn(o.created_at) AS ngay_tao, p.code AS ma_khach, p.name AS khach_hang,
       report.phuong_thuc(o.mode) AS phuong_thuc, report.chieu_hang(o.direction) AS chieu_hang,
       CASE o.status WHEN 0 THEN 'Chờ xác nhận' WHEN 1 THEN 'Đã xác nhận' WHEN 2 THEN 'Đã xếp lịch' WHEN 3 THEN 'Đang vận chuyển' WHEN 4 THEN 'Đã giao' WHEN 5 THEN 'Hoàn tất' ELSE 'Đã huỷ' END AS trang_thai,
       coalesce(lo.name, o.pickup_address) AS diem_di, coalesce(ld.name, o.delivery_address) AS diem_den, lo.zone AS vung_di, ld.zone AS vung_den,
       o.packages AS so_kien, o.gross_kg AS kg, o.cbm AS m3, o.containers AS so_cont, o.container_type AS loai_cont, o.cargo_description AS ten_hang,
       o.delivery_due AS hen_giao, o.delivered_at AS giao_luc, report.ngay_vn(o.delivered_at) AS ngay_giao,
       (o.delivered_at > o.delivery_due OR (o.delivered_at IS NULL AND o.delivery_due < now() AND o.status < 4)) AS tre_hen,
       o.customer_ref AS so_po, u.full_name AS nhan_vien_kd, o.from_customer_app AS khach_tao_tren_app,
       coalesce(o.sales_user_id, p.sales_user_id) AS sales_user_id
FROM sales.orders o JOIN catalog.partners p ON p.id = o.customer_id
LEFT JOIN catalog.locations lo ON lo.id = o.origin_id LEFT JOIN catalog.locations ld ON ld.id = o.destination_id
LEFT JOIN core.users u ON u.id = o.sales_user_id;
COMMENT ON VIEW report.don_hang IS 'Đơn hàng: khách, phương thức, tuyến, khối lượng, hẹn giao, trễ hẹn, nhân viên kinh doanh.';

CREATE OR REPLACE VIEW report.doanh_thu_chi_phi AS
SELECT CASE c.side WHEN 0 THEN 'Doanh thu' ELSE 'Chi phí' END AS loai, c.date AS ngay, o.code AS so_don, s.code AS so_lo, t.code AS so_chuyen,
       p.name AS doi_tac, ci.name AS loai_phi, c.description AS dien_giai, c.quantity AS so_luong, c.unit_price AS don_gia, c.currency AS tien_te, c.exchange_rate AS ty_gia,
       c.amount_vnd AS so_tien_vnd, c.vat_vnd AS vat_vnd, st.code AS bang_ke,
       CASE WHEN c.side = 0 THEN coalesce(o.sales_user_id, p.sales_user_id) ELSE o.sales_user_id END AS sales_user_id
FROM finance.charges c JOIN catalog.partners p ON p.id = c.partner_id
LEFT JOIN sales.orders o ON o.id = c.order_id LEFT JOIN forwarding.shipments s ON s.id = c.shipment_id LEFT JOIN fleet.trips t ON t.id = c.trip_id
LEFT JOIN catalog.items ci ON ci.id = c.charge_code_id LEFT JOIN finance.statements st ON st.id = c.statement_id;
COMMENT ON VIEW report.doanh_thu_chi_phi IS 'Từng khoản doanh thu, chi phí (chưa VAT) gắn với đơn, lô hoặc chuyến.';

CREATE OR REPLACE VIEW report.chuyen_xe AS
SELECT t.code AS so_chuyen, coalesce(v.plate, t.external_plate) AS bien_so, v.type AS loai_xe, coalesce(d.full_name, t.external_driver) AS tai_xe,
       cp.name AS nha_xe_thue, (t.carrier_id IS NOT NULL) AS thue_ngoai, t.hire_cost AS cuoc_thue,
       t.planned_start AS gio_di_du_kien, t.started_at AS bat_dau, t.completed_at AS hoan_thanh, report.ngay_vn(t.completed_at) AS ngay_hoan_thanh,
       (t.end_odometer - t.start_odometer) AS km,
       CASE t.status WHEN 0 THEN 'Chưa giao xe' WHEN 1 THEN 'Đã giao xe' WHEN 2 THEN 'Đang chạy' WHEN 3 THEN 'Hoàn thành' ELSE 'Đã huỷ' END AS trang_thai,
       (SELECT count(*) FROM fleet.trip_stops x WHERE x.trip_id = t.id) AS so_diem_dung
FROM fleet.trips t LEFT JOIN fleet.vehicles v ON v.id = t.vehicle_id LEFT JOIN fleet.drivers d ON d.id = t.driver_id LEFT JOIN catalog.partners cp ON cp.id = t.carrier_id;
COMMENT ON VIEW report.chuyen_xe IS 'Chuyến xe nhà và xe thuê ngoài: xe, tài xế, giờ chạy, km, cước thuê.';

CREATE OR REPLACE VIEW report.khach_hang_doi_tac AS
SELECT p.code AS ma, p.name AS ten, p.is_customer AS la_khach_hang,
       CASE p.carrier WHEN 0 THEN NULL WHEN 1 THEN 'Nhà xe' WHEN 2 THEN 'Hãng tàu' WHEN 3 THEN 'Hãng bay' WHEN 4 THEN 'Chuyển phát nhanh' WHEN 5 THEN 'Đại lý' WHEN 6 THEN 'Đại lý hải quan' ELSE 'Khác' END AS loai_nha_cung_cap,
       p.tax_code AS ma_so_thue, p.country_code AS quoc_gia, p.contact_name AS nguoi_lien_he, p.phone AS dien_thoai, p.email,
       p.credit_limit AS han_muc_no, p.payment_term_days AS so_ngay_no, u.full_name AS nhan_vien_kd, p.is_active AS dang_giao_dich, p.sales_user_id
FROM catalog.partners p LEFT JOIN core.users u ON u.id = p.sales_user_id;
COMMENT ON VIEW report.khach_hang_doi_tac IS 'Khách hàng và nhà cung cấp: liên hệ, hạn mức nợ, nhân viên phụ trách.';

CREATE OR REPLACE VIEW report.bang_ke AS
SELECT s.code AS so_bang_ke, CASE s.kind WHEN 0 THEN 'Phải thu' ELSE 'Phải trả' END AS loai, p.name AS doi_tac, s.date AS ngay, s.due_date AS han_thanh_toan,
       s.amount AS truoc_vat, s.vat AS vat, s.total AS tong_tien, s.paid AS da_tra, s.total - s.paid AS con_lai,
       CASE s.status WHEN 0 THEN 'Nháp' WHEN 1 THEN 'Chờ thanh toán' WHEN 2 THEN 'Trả một phần' WHEN 3 THEN 'Đã thanh toán' ELSE 'Đã huỷ' END AS trang_thai,
       (s.status IN (1, 2) AND s.due_date < report.hom_nay()) AS qua_han, GREATEST(report.hom_nay() - s.due_date, 0) AS so_ngay_qua_han,
       s.external_invoice_no AS so_hoa_don, CASE WHEN s.kind = 0 THEN p.sales_user_id END AS sales_user_id
FROM finance.statements s JOIN catalog.partners p ON p.id = s.partner_id;
COMMENT ON VIEW report.bang_ke IS 'Bảng kê công nợ phải thu, phải trả: tổng, đã trả, còn lại, quá hạn.';

CREATE OR REPLACE VIEW report.thanh_toan AS
SELECT pm.paid_on AS ngay, st.code AS bang_ke, CASE st.kind WHEN 0 THEN 'Thu' ELSE 'Chi' END AS thu_chi, p.name AS doi_tac, pm.amount AS so_tien,
       CASE pm.method WHEN 0 THEN 'Chuyển khoản' WHEN 1 THEN 'Tiền mặt' ELSE 'Bù trừ' END AS hinh_thuc,
       CASE pm.status WHEN 0 THEN 'Chờ xác nhận' WHEN 1 THEN 'Đã xác nhận' ELSE 'Từ chối' END AS trang_thai,
       pm.reference AS noi_dung, pm.reported_by_customer AS khach_bao_chuyen, CASE WHEN st.kind = 0 THEN p.sales_user_id END AS sales_user_id
FROM finance.payments pm JOIN finance.statements st ON st.id = pm.statement_id JOIN catalog.partners p ON p.id = st.partner_id;
COMMENT ON VIEW report.thanh_toan IS 'Thanh toán theo bảng kê: thu từ khách, trả nhà cung cấp.';

CREATE OR REPLACE VIEW report.lo_hang AS
SELECT s.code AS so_lo, report.phuong_thuc(s.mode) AS phuong_thuc, report.chieu_hang(s.direction) AS chieu_hang, c.name AS hang_van_chuyen,
       s.booking_no AS booking, s.master_no AS van_don_chu, s.vessel_flight AS tau_chuyen_bay, s.voyage AS chuyen, po.name AS cang_di, pd.name AS cang_den,
       s.etd, s.eta, s.atd, s.ata,
       CASE s.status WHEN 0 THEN 'Đã đặt chỗ' WHEN 1 THEN 'Đang chạy' WHEN 2 THEN 'Đã đến' WHEN 3 THEN 'Đã đóng' ELSE 'Đã huỷ' END AS trang_thai,
       (SELECT count(*) FROM forwarding.containers x WHERE x.shipment_id = s.id) AS so_cont,
       (SELECT count(*) FROM forwarding.shipment_orders x WHERE x.shipment_id = s.id) AS so_don
FROM forwarding.shipments s LEFT JOIN catalog.partners c ON c.id = s.carrier_id
LEFT JOIN catalog.locations po ON po.id = s.origin_port_id LEFT JOIN catalog.locations pd ON pd.id = s.dest_port_id;
COMMENT ON VIEW report.lo_hang IS 'Lô hàng quốc tế: hãng, vận đơn, cảng, ngày đi / đến, số container, số đơn.';

CREATE OR REPLACE VIEW report.bao_gia AS
SELECT q.code AS so_bao_gia, report.ngay_vn(q.created_at) AS ngay_lap, p.name AS khach_hang, report.phuong_thuc(q.mode) AS phuong_thuc,
       lo.name AS diem_di, ld.name AS diem_den, q.total_vnd AS tong_tien_vnd, q.valid_until AS hieu_luc_den,
       CASE q.status WHEN 0 THEN 'Nháp' WHEN 1 THEN 'Đã gửi' WHEN 2 THEN 'Khách đồng ý' WHEN 3 THEN 'Khách từ chối' ELSE 'Hết hạn' END AS trang_thai,
       u.full_name AS nhan_vien_kd, coalesce(q.sales_user_id, p.sales_user_id) AS sales_user_id
FROM sales.quotations q JOIN catalog.partners p ON p.id = q.customer_id
LEFT JOIN catalog.locations lo ON lo.id = q.origin_id LEFT JOIN catalog.locations ld ON ld.id = q.destination_id LEFT JOIN core.users u ON u.id = q.sales_user_id;
COMMENT ON VIEW report.bao_gia IS 'Báo giá: khách, tuyến, tổng tiền gồm VAT, trạng thái, nhân viên kinh doanh.';

CREATE OR REPLACE VIEW report.chi_phi_tai_xe AS
SELECT e.at AS luc, report.ngay_vn(e.at) AS ngay, t.code AS so_chuyen, d.full_name AS tai_xe, i.name AS loai, e.amount AS so_tien, e.note AS ghi_chu,
       CASE e.status WHEN 0 THEN 'Chờ duyệt' WHEN 1 THEN 'Đã duyệt' ELSE 'Từ chối' END AS trang_thai, e.reject_reason AS ly_do_tu_choi
FROM fleet.driver_expenses e JOIN fleet.trips t ON t.id = e.trip_id LEFT JOIN fleet.drivers d ON d.id = e.driver_id LEFT JOIN catalog.items i ON i.id = e.type_id;
COMMENT ON VIEW report.chi_phi_tai_xe IS 'Chi phí tài xế ghi trên app: loại, số tiền, trạng thái duyệt.';

CREATE OR REPLACE VIEW report.nhien_lieu AS
SELECT f.at AS luc, report.ngay_vn(f.at) AS ngay, v.plate AS bien_so, v.type AS loai_xe, f.liters AS so_lit, f.amount AS so_tien, f.odometer_km AS so_km,
       v.fuel_norm AS dinh_muc_l_100km, f.station AS noi_do, t.code AS so_chuyen
FROM fleet.fuel_logs f JOIN fleet.vehicles v ON v.id = f.vehicle_id LEFT JOIN fleet.trips t ON t.id = f.trip_id;
COMMENT ON VIEW report.nhien_lieu IS 'Các lần đổ nhiên liệu: xe, số lít, số tiền, số km, định mức.';

CREATE OR REPLACE VIEW report.xe AS
SELECT v.plate AS bien_so, v.type AS loai_xe, v.brand AS hang_xe, v.year AS nam_sx, v.payload_kg AS tai_trong_kg, v.volume_cbm AS the_tich_m3, v.is_reefer AS xe_lanh,
       v.odometer_km AS so_km, v.fuel_norm AS dinh_muc_l_100km, v.inspection_expiry AS han_dang_kiem, v.insurance_expiry AS han_bao_hiem, v.badge_expiry AS han_phu_hieu
FROM fleet.vehicles v;
COMMENT ON VIEW report.xe IS 'Danh sách xe: tải trọng, định mức nhiên liệu, hạn giấy tờ.';

DO $do$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'qlvc_report') THEN CREATE ROLE qlvc_report NOLOGIN; END IF;
  EXECUTE format('GRANT qlvc_report TO %I', current_user);
  GRANT USAGE ON SCHEMA report TO qlvc_report;
  GRANT SELECT ON ALL TABLES IN SCHEMA report TO qlvc_report;
  GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA report TO qlvc_report;
EXCEPTION WHEN insufficient_privilege THEN
  RAISE NOTICE 'Không tạo được role qlvc_report (thiếu quyền CREATEROLE): báo cáo động sẽ không chạy cho đến khi quản trị database tạo role này.';
END
$do$;
""";

    private const string DropViewsSql = "DROP SCHEMA IF EXISTS report CASCADE;";
}
