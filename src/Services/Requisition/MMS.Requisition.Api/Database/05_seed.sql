/* Du lieu mau. Chi chen khi bang con trong. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[CostCenters])
BEGIN
SET IDENTITY_INSERT dbo.[CostCenters] ON;
INSERT INTO dbo.[CostCenters] ([Id],[Code],[Name],[DepartmentId],[IsDefault],[ContactName],[ContactEmail],[ContactPhone],[IsActive],[CreatedAt]) VALUES
(1,N'CC-PROD-01',N'Production Line 1 & 2 Operations',1,1,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(2,N'CC-MAIN-01',N'Plant Maintenance & Utilities',2,1,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(3,N'CC-ENGR-01',N'Industrial Engineering & Tooling',3,1,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(4,N'CC-QUAL-01',N'Quality Assurance & Lab Testing',4,1,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(5,N'CC-RND-01',N'R&D Prototyping & New Models',5,1,N'Hoàng Đức Anh (PM)',N'anh.hoang@mms-factory.vn',N'Ext. 2208 / 0901-234-208',1,N'2026-12-27T05:46:47'),
(6,N'CC-LOGI-01',N'Warehouse & Internal Logistics',6,1,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(7,N'CC-PURC-01',N'Purchasing & Supplier Operations',7,1,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(8,N'CC-HSE-01',N'Health, Safety & Environment',8,1,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(9,N'CC-PROD-02',N'Production Line 2 — Assembly',1,0,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(10,N'CC-PROD-03',N'Production Line 3 — Packaging & Final',1,0,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(11,N'CC-MAIN-02',N'Electrical & Automation Maintenance',2,0,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(12,N'CC-MAIN-03',N'HVAC, Boiler & Plant Utilities',2,0,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(13,N'CC-ENGR-02',N'Mold, Jig & Fixture Workshop',3,0,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(14,N'CC-ENGR-03',N'Process Improvement & Automation',3,0,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(15,N'CC-QUAL-02',N'Incoming & In-Process QC (IQC/IPQC)',4,0,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(16,N'CC-QUAL-03',N'Metrology & Calibration Lab',4,0,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(17,N'CC-RND-02',N'New Product Testing & Validation',5,0,N'Hoàng Đức Anh (PM)',N'anh.hoang@mms-factory.vn',N'Ext. 2208 / 0901-234-208',1,N'2026-12-27T05:46:47'),
(18,N'CC-RND-03',N'Material Lab & Reliability Trial',5,0,N'Hoàng Đức Anh (PM)',N'anh.hoang@mms-factory.vn',N'Ext. 2208 / 0901-234-208',1,N'2026-12-27T05:46:47'),
(19,N'CC-LOGI-02',N'Finished Goods & Shipping Dock',6,0,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(20,N'CC-LOGI-03',N'Forklift & Material Handling Fleet',6,0,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(21,N'CC-PURC-02',N'Supplier Quality & Sample Sourcing',7,0,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',1,N'2026-12-27T05:46:47'),
(22,N'CC-HSE-02',N'Fire Protection & Emergency Response',8,0,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47'),
(23,N'CC-HSE-03',N'Waste Treatment & Environmental Lab',8,0,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',1,N'2026-12-27T05:46:47');
SET IDENTITY_INSERT dbo.[CostCenters] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[WbsCodes])
BEGIN
SET IDENTITY_INSERT dbo.[WbsCodes] ON;
INSERT INTO dbo.[WbsCodes] ([Id],[Code],[Name],[Category],[CostCenterId],[DepartmentId],[MonthlyBudget],[ContactName],[ContactEmail],[ContactPhone],[ValidFrom],[ValidTo],[IsActive],[CreatedAt]) VALUES
(1,N'OPX-2026-ENGR-01',N'Engineering Jigs & Fixtures',N'OPX',3,3,12000000.00,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(2,N'OPX-2026-HSE-01',N'PPE & Plant Safety Equipment',N'OPX',8,8,12000000.00,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(3,N'OPX-2026-LOGI-01',N'Packaging & Warehouse Supplies',N'OPX',6,6,9000000.00,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(4,N'MNT-2026-MAIN-01',N'Preventive Maintenance Monthly Pool',N'MNT',2,2,15000000.00,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(5,N'MNT-2026-MAIN-02',N'Emergency Breakdown & Overhaul',N'MNT',2,2,8000000.00,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(6,N'OPX-2026-PROD-01',N'Production Consumables & Spare Parts',N'OPX',1,1,25000000.00,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(7,N'CAP-2026-PROD-02',N'Line 2 Automation Upgrade 2026',N'CAP',1,1,40000000.00,N'Hoàng Đức Anh (PM)',N'anh.hoang@mms-factory.vn',N'Ext. 2208 / 0901-234-208',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(8,N'OPX-2026-PURC-01',N'Procurement Operations & Samples',N'OPX',7,7,6000000.00,N'Đỗ Thị Hương (Finance)',N'huong.do@mms-factory.vn',N'Ext. 2101 / 0901-234-101',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(9,N'OPX-2026-QUAL-01',N'QA Lab Calibration & Supplies',N'OPX',4,4,10000000.00,N'Lê Hoàng Minh (GPS)',N'minh.le@mms-factory.vn',N'Ext. 2105 / 0901-234-105',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47'),
(10,N'PRJ-2026-RND-01',N'Next-Gen Prototype Materials',N'PRJ',5,5,18000000.00,N'Hoàng Đức Anh (PM)',N'anh.hoang@mms-factory.vn',N'Ext. 2208 / 0901-234-208',N'2026-01-01',N'2026-12-31',1,N'2026-12-27T05:46:47');
SET IDENTITY_INSERT dbo.[WbsCodes] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[BudgetPeriods])
BEGIN
SET IDENTITY_INSERT dbo.[BudgetPeriods] ON;
INSERT INTO dbo.[BudgetPeriods] ([Id],[Code],[Name],[StartDate],[EndDate],[Status],[CreatedAt]) VALUES
(1,N'FY2026',N'Năm tài chính 2026',N'2026-01-01',N'2026-12-31',N'Open',N'2026-12-27T05:46:43.995');
SET IDENTITY_INSERT dbo.[BudgetPeriods] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[DepartmentBudgets])
BEGIN
SET IDENTITY_INSERT dbo.[DepartmentBudgets] ON;
INSERT INTO dbo.[DepartmentBudgets] ([Id],[DepartmentId],[BudgetPeriodId],[BudgetAmount],[AdjustedAmount],[ReservedAmount],[UsedAmount],[RefundedAmount],[CreatedAt],[UpdatedAt]) VALUES
(1,1,1,100000000.00,0.00,0.00,65000000.00,0.00,N'2026-12-27T05:46:44.010',NULL),
(2,2,1,80000000.00,0.00,0.00,50000000.00,0.00,N'2026-12-27T05:46:44.010',NULL),
(3,3,1,120000000.00,0.00,0.00,90000000.00,0.00,N'2026-12-27T05:46:44.010',NULL),
(4,4,1,50000000.00,0.00,0.00,20000000.00,0.00,N'2026-12-27T05:46:44.010',NULL);
SET IDENTITY_INSERT dbo.[DepartmentBudgets] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[IssueApprovalRules])
BEGIN
SET IDENTITY_INSERT dbo.[IssueApprovalRules] ON;
INSERT INTO dbo.[IssueApprovalRules] ([Id],[RuleName],[DepartmentId],[RequesterUserId],[RequesterJobTitle],[LeaderApproverUserId],[LeaderEmail],[LeaderPhone],[BackupLeaderUserId],[BackupLeaderEmail],[BackupLeaderPhone],[GpsApproverUserId],[GpsEmail],[GpsPhone],[CcEmails],[Priority],[IsActive],[Note],[CreatedAt],[CreatedBy],[UpdatedAt],[UpdatedBy]) VALUES
(1,N'SX Line 1 (Nguyễn Văn Yêu Cầu -> Trần Thị Trưởng)',1,9,N'Nhân viên SX Line 1',10,N'leader@mms.demo',N'0900000003',NULL,NULL,NULL,2,N'gps@mms.demo',N'0900000004',N'pm@mms.demo',10,1,N'Phân quyền đích danh User A -> Sếp E',N'2026-12-27T05:46:46.603',NULL,NULL,NULL),
(2,N'SX Line 2 (Lê Văn Line 2 -> Phạm Minh Ca 2)',1,17,N'Nhân viên SX Line 2',18,N'leader.sx2@mms.demo',N'0902000002',NULL,NULL,NULL,2,N'gps@mms.demo',N'0900000004',NULL,10,1,N'Phân quyền đích danh User B -> Sếp F',N'2026-12-27T05:46:46.605',NULL,NULL,NULL),
(3,N'Phòng Bảo trì -> Ngô Thị Bảo Trì',2,NULL,N'Kỹ sư bảo trì',8,N'leader2@mms.demo',N'0900000010',NULL,NULL,NULL,2,N'gps@mms.demo',N'0900000004',NULL,50,1,N'Áp dụng theo phòng ban & chức vụ',N'2026-12-27T05:46:46.605',NULL,NULL,NULL),
(4,N'Phòng Kỹ thuật -> Nguyễn Minh Kỹ Thuật',3,NULL,NULL,11,N'engr.lead@mms.demo',N'0900000011',NULL,NULL,NULL,2,N'gps@mms.demo',N'0900000004',NULL,100,1,N'Quy tắc mặc định phòng Kỹ thuật',N'2026-12-27T05:46:46.605',NULL,NULL,NULL),
(5,N'Phòng Chất lượng -> Trần Thị Chất Lượng',4,NULL,NULL,12,N'qual.lead@mms.demo',N'0900000012',NULL,NULL,NULL,2,N'gps@mms.demo',N'0900000004',NULL,100,1,N'Quy tắc mặc định phòng Chất lượng',N'2026-12-27T05:46:46.605',NULL,NULL,NULL);
SET IDENTITY_INSERT dbo.[IssueApprovalRules] OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.[BudgetTransactions])
BEGIN
SET IDENTITY_INSERT dbo.[BudgetTransactions] ON;
INSERT INTO dbo.[BudgetTransactions] ([Id],[DepartmentBudgetId],[TransactionType],[Amount],[IssueRequestId],[ReferenceNo],[Reason],[BalanceAfter],[CreatedByUserId],[CreatedByUserName],[CreatedAt]) VALUES
(1,1,N'Consume',65000000.00,NULL,N'OPENING-PROD',N'Số dư đầu kỳ chuyển sang từ hệ thống cũ',35000000.00,NULL,N'system',N'2026-12-27T05:46:44.021'),
(2,2,N'Consume',50000000.00,NULL,N'OPENING-MAIN',N'Số dư đầu kỳ chuyển sang từ hệ thống cũ',30000000.00,NULL,N'system',N'2026-12-27T05:46:44.021'),
(3,3,N'Consume',90000000.00,NULL,N'OPENING-ENGR',N'Số dư đầu kỳ chuyển sang từ hệ thống cũ',30000000.00,NULL,N'system',N'2026-12-27T05:46:44.021'),
(4,4,N'Consume',20000000.00,NULL,N'OPENING-QUAL',N'Số dư đầu kỳ chuyển sang từ hệ thống cũ',30000000.00,NULL,N'system',N'2026-12-27T05:46:44.021');
SET IDENTITY_INSERT dbo.[BudgetTransactions] OFF;
END
GO

