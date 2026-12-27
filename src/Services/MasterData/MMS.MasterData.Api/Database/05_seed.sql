/* Du lieu mau. Chi chen khi bang con trong. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[Departments])
BEGIN
SET IDENTITY_INSERT dbo.[Departments] ON;
INSERT INTO dbo.[Departments] ([Id],[Code],[Name],[ManagerUserId],[IsActive],[CreatedAt],[CreatedBy],[UpdatedAt],[UpdatedBy]) VALUES
(1,N'PROD',N'Production',10,1,N'2026-12-27T05:12:51.537',NULL,N'2026-12-27T05:12:51.940',NULL),
(2,N'MAIN',N'Maintenance',8,1,N'2026-12-27T05:12:51.537',NULL,N'2026-12-27T05:12:51.940',NULL),
(3,N'ENGR',N'Engineering',11,1,N'2026-12-27T05:12:51.537',NULL,N'2026-12-27T05:12:53.903',NULL),
(4,N'QUAL',N'Quality',12,1,N'2026-12-27T05:12:51.537',NULL,N'2026-12-27T05:12:53.903',NULL),
(5,N'RND',N'Research & Development',NULL,1,N'2026-12-27T05:12:53.877',NULL,NULL,NULL),
(6,N'LOGI',N'Logistics & Warehouse',2,1,N'2026-12-27T05:12:53.877',NULL,N'2026-12-27T05:12:53.903',NULL),
(7,N'PURC',N'Purchasing & Procurement',15,1,N'2026-12-27T05:12:53.877',NULL,N'2026-12-27T05:12:53.903',NULL),
(8,N'HSE',N'Health, Safety & Environment',NULL,1,N'2026-12-27T05:12:53.877',NULL,NULL,NULL);
SET IDENTITY_INSERT dbo.[Departments] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[Warehouses])
BEGIN
SET IDENTITY_INSERT dbo.[Warehouses] ON;
INSERT INTO dbo.[Warehouses] ([Id],[Code],[Name],[WarehouseType],[Description],[IsActive],[CreatedAt],[CreatedBy],[UpdatedAt],[UpdatedBy]) VALUES
(1,N'WH-GPS',N'GPS Warehouse',N'GPS',N'Kho vật tư chính',1,N'2026-12-27T05:12:51.551',NULL,NULL,NULL),
(2,N'WH-PNT',N'Paint Warehouse',N'Paint',N'Kho sơn; một số vật tư đi thẳng, không qua GPS',1,N'2026-12-27T05:12:51.551',NULL,NULL,NULL),
(3,N'WH-SPC',N'Special Warehouse',N'Special',N'Kho vật tư đặc biệt',1,N'2026-12-27T05:12:51.551',NULL,NULL,NULL),
(4,N'WH-MRO',N'MRO Maintenance Warehouse',N'Other',N'Kho phụ tùng bảo trì & tự động hóa nhà máy',1,N'2026-12-27T05:12:53.862',NULL,NULL,NULL),
(5,N'WH-CHM',N'Chemical Storage',N'Special',N'Kho lưu trữ hóa chất, dầu mỡ và dung môi',1,N'2026-12-27T05:12:53.862',NULL,NULL,NULL),
(6,N'WH-TOOL',N'Tooling & Jig Warehouse',N'Other',N'Kho dao cụ cắt gọt, đồ gá và thiết bị đo',1,N'2026-12-27T05:12:53.862',NULL,NULL,NULL);
SET IDENTITY_INSERT dbo.[Warehouses] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[WarehouseBins])
BEGIN
SET IDENTITY_INSERT dbo.[WarehouseBins] ON;
INSERT INTO dbo.[WarehouseBins] ([Id],[WarehouseId],[Code],[Name],[IsActive],[CreatedAt],[CreatedBy],[UpdatedAt],[UpdatedBy],[ZoneCode],[RackCode],[ShelfLevel],[BinPurpose]) VALUES
(1,1,N'A-01',N'Kệ A - Tầng 1',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(2,1,N'A-02',N'Kệ A - Tầng 2',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(3,1,N'B-01',N'Kệ B - Tầng 1',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(4,1,N'B-02',N'Kệ B - Tầng 2',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(5,2,N'P-01',N'Khu sơn 1',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(6,2,N'P-02',N'Khu sơn 2',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(7,3,N'S-01',N'Khu đặc biệt 1',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(8,3,N'S-02',N'Khu đặc biệt 2',1,N'2026-12-27T05:12:51.580',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(9,4,N'M-01',N'Kệ phụ tùng cơ khí',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(10,4,N'M-02',N'Kệ cảm biến & PLC',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(11,4,N'M-03',N'Kệ khí nén & van',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(12,5,N'C-01',N'Khu hóa chất dễ cháy',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(13,5,N'C-02',N'Khu dầu thủy lực & mỡ',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(14,6,N'T-01',N'Tủ dao phay & mũi khoan',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(15,6,N'T-02',N'Tủ thiết bị đo kiểm QC',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(16,1,N'C-01',N'Kệ C - Hàng tiêu hao nhanh',1,N'2026-12-27T05:12:53.874',NULL,NULL,NULL,N'Z-MAIN',NULL,NULL,N'Storage'),
(17,1,N'QC-01',N'QC Quarantine Area',1,N'2026-12-27T05:12:56.851',NULL,NULL,NULL,N'Z-QC',N'QC',N'L1',N'Quarantine'),
(18,2,N'QC-01',N'QC Quarantine Area',1,N'2026-12-27T05:12:56.851',NULL,NULL,NULL,N'Z-QC',N'QC',N'L1',N'Quarantine'),
(19,3,N'QC-01',N'QC Quarantine Area',1,N'2026-12-27T05:12:56.851',NULL,NULL,NULL,N'Z-QC',N'QC',N'L1',N'Quarantine'),
(20,4,N'QC-01',N'QC Quarantine Area',1,N'2026-12-27T05:12:56.851',NULL,NULL,NULL,N'Z-QC',N'QC',N'L1',N'Quarantine'),
(21,5,N'QC-01',N'QC Quarantine Area',1,N'2026-12-27T05:12:56.851',NULL,NULL,NULL,N'Z-QC',N'QC',N'L1',N'Quarantine'),
(22,6,N'QC-01',N'QC Quarantine Area',1,N'2026-12-27T05:12:56.851',NULL,NULL,NULL,N'Z-QC',N'QC',N'L1',N'Quarantine'),
(23,1,N'NG-01',N'NG / Scrap Holding Area',1,N'2026-12-27T05:12:56.870',NULL,NULL,NULL,N'Z-NG',N'NG',N'L1',N'NG_Scrap'),
(24,2,N'NG-01',N'NG / Scrap Holding Area',1,N'2026-12-27T05:12:56.870',NULL,NULL,NULL,N'Z-NG',N'NG',N'L1',N'NG_Scrap'),
(25,3,N'NG-01',N'NG / Scrap Holding Area',1,N'2026-12-27T05:12:56.870',NULL,NULL,NULL,N'Z-NG',N'NG',N'L1',N'NG_Scrap'),
(26,4,N'NG-01',N'NG / Scrap Holding Area',1,N'2026-12-27T05:12:56.870',NULL,NULL,NULL,N'Z-NG',N'NG',N'L1',N'NG_Scrap'),
(27,5,N'NG-01',N'NG / Scrap Holding Area',1,N'2026-12-27T05:12:56.870',NULL,NULL,NULL,N'Z-NG',N'NG',N'L1',N'NG_Scrap'),
(28,6,N'NG-01',N'NG / Scrap Holding Area',1,N'2026-12-27T05:12:56.870',NULL,NULL,NULL,N'Z-NG',N'NG',N'L1',N'NG_Scrap');
SET IDENTITY_INSERT dbo.[WarehouseBins] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[Suppliers])
BEGIN
SET IDENTITY_INSERT dbo.[Suppliers] ON;
INSERT INTO dbo.[Suppliers] ([Id],[Code],[Name],[ContactName],[Email],[Phone],[Address],[IsActive],[CreatedAt],[CreatedBy],[UpdatedAt],[UpdatedBy]) VALUES
(1,N'SUP-001',N'Công ty TNHH Vật tư Công nghiệp Minh Phát',N'Nguyễn Văn An',N'sales@minhphat.demo',N'0281234567',N'Khu CN Tân Bình, TP.HCM',1,N'2026-12-27T05:12:51.607',NULL,NULL,NULL),
(2,N'SUP-002',N'Công ty CP Thiết bị Điện Hoàng Gia',N'Trần Thị Bình',N'sales@hoanggia.demo',N'0287654321',N'Khu CN Biên Hòa, Đồng Nai',1,N'2026-12-27T05:12:51.607',NULL,NULL,NULL),
(3,N'SUP-003',N'Công ty TNHH Sơn Công nghiệp Đại Việt',N'Lê Minh Cường',N'sales@daiviet.demo',N'0283344556',N'Khu CN Sóng Thần, Bình Dương',1,N'2026-12-27T05:12:51.607',NULL,NULL,NULL),
(4,N'SUP-004',N'Công ty CP Bảo hộ Lao động An Toàn Việt',N'Phạm Thu Dung',N'sales@antoanviet.demo',N'0289988776',N'Quận 7, TP.HCM',1,N'2026-12-27T05:12:51.607',NULL,NULL,NULL),
(5,N'SUP-005',N'Công ty TNHH Vòng bi & Truyền động SKF Việt Nam',N'Đỗ Quang Huy',N'orders@skf-vn.demo',N'0283822110',N'Khu CN Amata, Biên Hòa, Đồng Nai',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(6,N'SUP-006',N'Công ty CP Dầu nhờn & Hóa chất Petrolimex CN',N'Hoàng Minh Tuấn',N'b2b@petrolimex-cn.demo',N'0243776543',N'Khu CN Thăng Long, Hà Nội',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(7,N'SUP-007',N'Công ty TNHH Cơ khí Chính xác Thăng Long',N'Vũ Thị Lan Anh',N'kinhdoanh@thanglong.demo',N'0243991234',N'Khu CN Quang Minh, Hà Nội',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(8,N'SUP-008',N'Công ty CP Cáp điện & Chiếu sáng Cadivi Tech',N'Bùi Đức Mạnh',N'sales@cadivitech.demo',N'0283556789',N'Quận 1, TP.HCM',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(9,N'SUP-009',N'Công ty TNHH Van & Băng tải Công nghiệp Á Châu',N'Ngô Thanh Sơn',N'contact@achau-ind.demo',N'0274388990',N'Khu CN VSIP 1, Bình Dương',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(10,N'SUP-010',N'Công ty TNHH Vật tư Tiêu hao Nhà máy Sao Mai',N'Lý Ngọc Trâm',N'supply@saomai-mro.demo',N'0283667788',N'Khu CN Hiệp Phước, TP.HCM',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(11,N'SUP-011',N'Công ty TNHH Khí nén & Thủy lực SMC Việt Nam',N'Trịnh Quốc Bảo',N'sales@smc-vn.demo',N'0283775123',N'Khu CN Long Đức, Đồng Nai',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(12,N'SUP-012',N'Công ty CP Tự động hóa Công nghiệp Tân Tiến',N'Phan Hải Nam',N'automation@tantien.demo',N'0243855667',N'Quận Cầu Giấy, Hà Nội',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(13,N'SUP-013',N'Công ty TNHH Dụng cụ Cắt gọt & Gia công Nippon',N'Nguyễn Thảo Vy',N'orders@nippon-tools.demo',N'0283911223',N'Khu Công nghệ cao, TP.Thủ Đức',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(14,N'SUP-014',N'Công ty CP Hóa chất & Dung môi Công nghiệp Đông Á',N'Võ Văn Kiệt',N'chem@donga-chem.demo',N'0274366554',N'Khu CN Mỹ Phước 3, Bình Dương',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL),
(15,N'SUP-015',N'Công ty TNHH Thiết bị Đo lường & Kiểm định Việt Nhật',N'Đặng Minh Khôi',N'sales@vietnhat-qc.demo',N'0283844998',N'Quận Tân Bình, TP.HCM',1,N'2026-12-27T05:12:53.803',NULL,NULL,NULL);
SET IDENTITY_INSERT dbo.[Suppliers] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[MaterialCategories])
BEGIN
SET IDENTITY_INSERT dbo.[MaterialCategories] ON;
INSERT INTO dbo.[MaterialCategories] ([Id],[Code],[Name],[IsActive],[CreatedAt]) VALUES
(1,N'MECH',N'Cơ khí',1,N'2026-12-27T05:12:51.590'),
(2,N'ELEC',N'Điện',1,N'2026-12-27T05:12:51.590'),
(3,N'PAINT',N'Sơn và dung môi',1,N'2026-12-27T05:12:51.590'),
(4,N'CONS',N'Vật tư tiêu hao',1,N'2026-12-27T05:12:51.590'),
(5,N'SAFE',N'Bảo hộ lao động',1,N'2026-12-27T05:12:51.590'),
(6,N'PNEU',N'Khí nén và thủy lực',1,N'2026-12-27T05:12:53.853'),
(7,N'AUTO',N'Tự động hóa và cảm biến',1,N'2026-12-27T05:12:53.853'),
(8,N'TOOL',N'Dụng cụ cắt gọt và gia công',1,N'2026-12-27T05:12:53.853'),
(9,N'CHEM',N'Hóa chất và tẩy rửa công nghiệp',1,N'2026-12-27T05:12:53.853'),
(10,N'MEAS',N'Thiết bị đo lường và kiểm định',1,N'2026-12-27T05:12:53.853');
SET IDENTITY_INSERT dbo.[MaterialCategories] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[UnitsOfMeasure])
BEGIN
SET IDENTITY_INSERT dbo.[UnitsOfMeasure] ON;
INSERT INTO dbo.[UnitsOfMeasure] ([Id],[Code],[Name],[DecimalPlaces],[IsActive]) VALUES
(1,N'PCS',N'Cái',0,1),
(2,N'KG',N'Kilogam',2,1),
(3,N'LIT',N'Lít',2,1),
(4,N'MET',N'Mét',2,1),
(5,N'SET',N'Bộ',0,1),
(6,N'BOX',N'Hộp',0,1),
(7,N'CAN',N'Can',0,1),
(8,N'DRUM',N'Phuy',0,1),
(9,N'ROLL',N'Cuộn',0,1),
(10,N'PAIR',N'Đôi',0,1),
(11,N'PACK',N'Gói',0,1),
(12,N'BAR',N'Thanh',0,1);
SET IDENTITY_INSERT dbo.[UnitsOfMeasure] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[ShortageReasons])
BEGIN
SET IDENTITY_INSERT dbo.[ShortageReasons] ON;
INSERT INTO dbo.[ShortageReasons] ([Id],[Code],[NameEn],[NameVi],[Scope],[SortOrder],[IsActive],[CreatedAt]) VALUES
(1,N'SR-01',N'Out of stock',N'Hết tồn kho',N'Picking',10,1,N'2026-12-27T05:12:55.704'),
(2,N'SR-02',N'Damaged in store',N'Hỏng trong kho',N'Picking',20,1,N'2026-12-27T05:12:55.704'),
(3,N'SR-03',N'Partial by request',N'Giao một phần theo yêu cầu',N'Both',30,1,N'2026-12-27T05:12:55.704'),
(4,N'SR-04',N'Wrong size on hand',N'Sai quy cách tồn',N'Picking',40,1,N'2026-12-27T05:12:55.704'),
(5,N'SR-05',N'Supplier short ship',N'Nhà cung cấp giao thiếu',N'Receiving',50,1,N'2026-12-27T05:12:55.704'),
(6,N'SR-06',N'Damaged in transit',N'Hỏng khi vận chuyển',N'Receiving',60,1,N'2026-12-27T05:12:55.704'),
(7,N'SR-07',N'Rejected at QC',N'Không đạt kiểm tra chất lượng',N'Receiving',70,1,N'2026-12-27T05:12:55.704'),
(8,N'SR-08',N'Back order agreed',N'Thống nhất giao sau',N'Both',80,1,N'2026-12-27T05:12:55.704');
SET IDENTITY_INSERT dbo.[ShortageReasons] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[SystemConfig])
BEGIN
INSERT INTO dbo.[SystemConfig] ([ConfigKey],[ConfigValue],[ValueType],[Description],[UpdatedAt],[UpdatedBy]) VALUES
(N'Budget.AllowNegative',N'false',N'bool',N'Không cho ngân sách âm',N'2026-12-27T05:12:51.765',NULL),
(N'Email.Enabled',N'true',N'bool',N'Bật gửi email thông báo',N'2026-12-27T05:12:51.765',NULL),
(N'Offline.AllowCompleteIssue',N'false',N'bool',N'OQ-07: không cho complete issue khi offline',N'2026-12-27T05:12:51.765',NULL),
(N'Picking.AllowForceRelease',N'true',N'bool',N'OQ-06: GPS/Admin được cưỡng chế giải phóng claim',N'2026-12-27T05:12:51.765',NULL),
(N'Picking.ClaimTimeoutMinutes',N'30',N'int',N'OQ-06: claim tự hết hạn sau N phút không có scan mới',N'2026-12-27T05:12:51.765',NULL),
(N'Sap.AmountToleranceAbsolute',N'10000',N'decimal',N'OQ-09: dung sai giá trị tuyệt đối (VND)',N'2026-12-27T05:12:51.765',NULL),
(N'Sap.AmountTolerancePercent',N'0.5',N'decimal',N'OQ-09: dung sai giá trị theo phần trăm',N'2026-12-27T05:12:51.765',NULL),
(N'Sap.QuantityTolerance',N'0',N'decimal',N'OQ-09: dung sai số lượng khi đối soát',N'2026-12-27T05:12:51.765',NULL),
(N'Transfer.RequireApproval',N'false',N'bool',N'OQ-08: chuyển kho không cần approval trong demo',N'2026-12-27T05:12:51.765',NULL);
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[Materials])
BEGIN
SET IDENTITY_INSERT dbo.[Materials] ON;
INSERT INTO dbo.[Materials] ([Id],[MaterialCode],[MaterialName],[Description],[CategoryId],[UomId],[DefaultWarehouseId],[DestinationWarehouseId],[BudgetRequired],[PackingRequired],[MasterMaterialSize],[FIFORequired],[StandardPrice],[MinStockLevel],[IsActive],[CreatedAt],[CreatedBy],[UpdatedAt],[UpdatedBy],[SupplierId],[AllowSizeRounding],[MaterialRoutingType],[DefaultBinId],[ExpiryDate],[RequiresIqc],[PickingStrategy],[MaxStockLevel],[SafetyStockLevel],[ExpiryWarningDays]) VALUES
(1,N'MAT-003',N'Mỡ bôi trơn EP2',N'Mỡ chịu nhiệt, đóng xô 18kg',4,2,1,1,1,0,1.0000,1,85000.00,50.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,6,0,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(2,N'MAT-013',N'Dầu thủy lực AW46',N'Kho đặc biệt, đóng can 20L',4,3,3,3,1,1,20.0000,1,42000.00,100.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,6,1,N'Normal',7,NULL,0,N'FIFO',NULL,NULL,30),
(3,N'MAT-014',N'Giẻ lau công nghiệp',N'Miễn ngân sách, không chia kiện',4,2,1,1,0,0,1.0000,0,25000.00,30.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,10,0,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(4,N'MAT-018',N'Bóng đèn LED nhà xưởng 40W',NULL,2,1,1,1,1,1,10.0000,1,165000.00,20.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,8,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(5,N'MAT-008',N'Cầu chì ống 10A 500V',NULL,2,1,1,1,1,1,20.0000,1,12000.00,100.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,2,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(6,N'MAT-009',N'Contactor 3 pha 25A',NULL,2,1,1,1,1,0,1.0000,1,680000.00,5.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,2,0,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(7,N'MAT-010',N'Cáp điện Cadivi 2x1.5mm²',N'Bán theo mét, không chia kiện',2,4,1,1,1,0,1.0000,1,18000.00,100.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,8,0,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(8,N'MAT-011',N'Bulong inox M10x50',NULL,1,1,1,1,1,1,100.0000,1,3500.00,500.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,7,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(9,N'MAT-012',N'Đai ốc inox M10',NULL,1,1,1,1,1,1,100.0000,1,1200.00,500.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,7,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(10,N'MAT-001',N'Vòng bi SKF 6204-2RS',N'Vòng bi cầu một dãy, có nắp chắn hai mặt',1,1,1,1,1,1,10.0000,1,100000.00,20.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,5,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(11,N'MAT-002',N'Dây curoa thang B-50',N'Dây curoa truyền động loại B',1,1,1,1,1,1,20.0000,1,250000.00,10.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,5,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(12,N'MAT-015',N'Phớt chặn dầu TC 35x52x7',NULL,1,1,1,1,1,1,10.0000,1,55000.00,20.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,1,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(13,N'MAT-016',N'Van bi inox DN25',N'Kho đặc biệt',1,1,3,3,1,0,1.0000,1,450000.00,5.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,9,0,N'Normal',7,NULL,0,N'FIFO',NULL,NULL,30),
(14,N'MAT-017',N'Băng tải PVC dày 3mm',N'Bán theo mét, kho đặc biệt',1,4,3,3,1,0,1.0000,1,380000.00,20.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,9,0,N'Normal',7,NULL,0,N'FIFO',NULL,NULL,30),
(15,N'MAT-019',N'Dung môi pha sơn Xylene',N'Đi thẳng Paint Warehouse',3,3,2,2,1,1,20.0000,1,55000.00,40.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,3,1,N'Paint',5,N'2027-12-27',0,N'FIFO',NULL,NULL,30),
(16,N'MAT-004',N'Sơn lót epoxy 2 thành phần',N'Đi thẳng Paint Warehouse, không qua GPS',3,3,2,2,1,1,10.0000,1,320000.00,30.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,3,1,N'Paint',5,N'2027-12-27',0,N'FIFO',NULL,NULL,30),
(17,N'MAT-005',N'Sơn phủ PU trắng',N'Đi thẳng Paint Warehouse, không qua GPS',3,3,2,2,1,1,10.0000,1,410000.00,30.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,3,1,N'Paint',5,N'2027-12-27',0,N'FIFO',NULL,NULL,30),
(18,N'MAT-006',N'Găng tay bảo hộ sợi phủ PU',N'Miễn kiểm tra ngân sách',5,1,1,1,0,1,10.0000,0,15000.00,200.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,4,1,N'Normal',1,N'2028-06-27',0,N'FIFO',NULL,NULL,30),
(19,N'MAT-007',N'Kính bảo hộ chống hóa chất',N'Miễn ngân sách, không chia kiện',5,1,1,1,0,0,1.0000,0,45000.00,50.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,4,0,N'Normal',1,N'2028-06-27',0,N'FIFO',NULL,NULL,30),
(20,N'MAT-020',N'Khẩu trang N95',N'Miễn ngân sách',5,1,1,1,0,1,50.0000,0,8000.00,300.0000,1,N'2026-12-27T05:12:51.710',NULL,NULL,NULL,4,1,N'Normal',1,N'2028-06-27',0,N'FIFO',NULL,NULL,30),
(21,N'MAT-030',N'Băng keo chịu nhiệt Kapton 20mm',N'Đóng lốc 12 cuộn, bắt buộc đặt tròn size lốc',4,9,1,1,0,1,12.0000,0,65000.00,36.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,10,1,N'Normal',1,NULL,0,N'FIFO',NULL,NULL,30),
(22,N'MAT-021',N'Xi lanh khí nén SMC CDJ2B16-50',N'Xi lanh hành trình 50mm, đặt theo hộp 5 cái',6,1,4,4,1,1,5.0000,1,485000.00,10.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,11,1,N'Normal',9,NULL,0,N'FIFO',NULL,NULL,30),
(23,N'MAT-022',N'Van điện từ khí nén 5/2 24VDC',N'Van điều khiển SMC SY5120, cho phép nhập lẻ',6,1,4,4,1,0,1.0000,1,620000.00,8.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,11,0,N'Normal',9,NULL,0,N'FIFO',NULL,NULL,30),
(24,N'MAT-023',N'Cảm biến tiệm cận Omron E2E-X5ME1',N'Cảm biến từ M18, đóng hộp 10 cái tròn size',7,1,4,4,1,1,10.0000,1,340000.00,15.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,12,1,N'Normal',9,NULL,0,N'FIFO',NULL,NULL,30),
(25,N'MAT-024',N'Biến tần Mitsubishi FR-E820 1.5kW',N'Thiết bị tự động hóa giá trị cao, đặt lẻ từng bộ',7,5,4,4,1,0,1.0000,1,5400000.00,2.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,12,0,N'Normal',9,NULL,0,N'FIFO',NULL,NULL,30),
(26,N'MAT-025',N'Dao phay ngón hợp kim D10 4 me',N'Đóng hộp 10 cây, bắt buộc đặt tròn size hộp',8,1,6,6,1,1,10.0000,1,295000.00,20.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,13,1,N'Normal',14,NULL,0,N'FIFO',NULL,NULL,30),
(27,N'MAT-026',N'Mũi khoan thép gió HSS D6.5',N'Đóng gói 20 mũi/hộp, bắt buộc tròn size',8,1,6,6,1,1,20.0000,1,42000.00,40.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,13,1,N'Normal',14,NULL,0,N'FIFO',NULL,NULL,30),
(28,N'MAT-027',N'Dung dịch tẩy dầu mỡ kim loại 20L',N'Đóng can 20L chuẩn, đặt theo bội số can',9,7,5,5,1,1,4.0000,1,560000.00,12.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,14,1,N'Normal',12,N'2027-12-27',0,N'FIFO',NULL,NULL,30),
(29,N'MAT-028',N'Cồn công nghiệp IPA 99.9%',N'Phuy 200L lưu kho hóa chất, nhập lẻ theo phuy',9,8,5,5,1,0,1.0000,1,3800000.00,3.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,14,0,N'Normal',12,N'2027-12-27',0,N'FIFO',NULL,NULL,30),
(30,N'MAT-029',N'Thước cặp điện tử Mitutoyo 150mm',N'Thiết bị đo kiểm QC độ chính xác 0.01mm',10,1,6,6,1,0,1.0000,1,2650000.00,4.0000,1,N'2026-12-27T05:12:54.050',NULL,NULL,NULL,15,0,N'Normal',14,NULL,0,N'FIFO',NULL,NULL,30);
SET IDENTITY_INSERT dbo.[Materials] OFF;
END
GO

