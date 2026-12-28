import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { MatTabsModule } from '@angular/material/tabs';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { PackageItem } from '../../../core/models/inventory.models';
import { PurchaseOrder, PurchaseOrderStatusInfo } from '../../../core/models/purchasing.models';
import { toApiError } from '../../../core/services/api-error';
import { NotificationService } from '../../../core/services/notification.service';
import { PurchaseOrdersService } from '../../../core/services/purchasing.service';
import { waitUntil } from '../../../core/services/wait-until';
import { QrCode } from '../../../shared/components/qr-code/qr-code';
import { buildPackageLabelViews } from '../../../shared/package-labels';
import { waitForPrintImages } from '../../../shared/print';

@Component({
  selector: 'app-purchase-order-detail',
  imports: [
    RouterLink,
    DatePipe,
    DecimalPipe,
    QrCode,
    MatCardModule,
    MatTableModule,
    MatTabsModule,
    MatButtonModule,
    MatIconModule,
    MatDividerModule,
    MatProgressBarModule,
    MatTooltipModule,
  ],
  templateUrl: './purchase-order-detail.html',
  styleUrl: './purchase-orders.scss',
})
export class PurchaseOrderDetailPage {
  private readonly orders = inject(PurchaseOrdersService);
  private readonly notifications = inject(NotificationService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly id = input.required<number, string>({ transform: (value) => Number(value) });

  readonly order = signal<PurchaseOrder | null>(null);
  readonly packages = signal<PackageItem[]>([]);
  readonly printMode = signal<'voucher' | 'detail'>('voucher');
  readonly loading = signal(false);
  readonly working = signal(false);

  readonly labelViews = computed(() => {
    const po = this.order();
    if (!po) {
      return [];
    }
    return buildPackageLabelViews(
      this.packages(),
      po.lines,
      po.warehouseCode,
      po.binCode,
      po.status === 'Sent' || po.status === 'PartiallyReceived' || po.status === 'Completed'
        ? po.poNumber
        : null,
    );
  });

  readonly lineColumns = [
    'lineNumber',
    'material',
    'orderedQuantity',
    'receivedQuantity',
    'packages',
    'unitPrice',
    'lineAmount',
  ];

  // E36: hỏi đúng mã quyền endpoint đòi, không hỏi tên role.
  readonly canWrite = computed(() => this.auth.hasPermission('PurchaseOrders.Create'));

  readonly canReceive = computed(
    () =>
      this.auth.hasPermission('PoReceiving.Operate') &&
      (this.order()?.status === 'Sent' || this.order()?.status === 'PartiallyReceived'),
  );

  constructor() {
    queueMicrotask(() => this.load());
  }

  statusTone(): string {
    const status = this.order()?.status;
    return status ? (PurchaseOrderStatusInfo[status]?.tone ?? 'neutral') : 'neutral';
  }

  submit(): void {
    this.act(this.orders.submit(this.id()), 'Purchase order submitted for approval.');
  }

  send(): void {
    this.act(this.orders.send(this.id()), 'Email sent to supplier and package QR codes generated.');
  }

  resendEmail(): void {
    this.working.set(true);
    this.orders.resendEmail(this.id()).subscribe({
      next: () => {
        this.working.set(false);
        this.notifications.success('Purchase order & QR email queued for resending to supplier.');
      },
      error: (err: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(err).message);
      },
    });
  }

  editDraft(): void {
    void this.router.navigate(['/purchase-orders', this.id(), 'edit']);
  }

  cancel(): void {
    const reason = window.prompt('Reason for cancelling this order?');

    if (!reason?.trim()) {
      return;
    }

    this.act(this.orders.cancel(this.id(), reason.trim()), 'Purchase order cancelled.');
  }

  openReceiving(): void {
    void this.router.navigate(['/barcode-receiving', this.id()]);
  }

  /** Thời điểm in, in ở chân phiếu. */
  printedAt = new Date();

  /** In phiếu PO tổng hợp (không gồm trang tem kiện). */
  print(): void {
    this.printMode.set('voucher');
    this.printedAt = new Date();
    void waitForPrintImages().then(() => window.print());
  }

  /** In riêng bộ tem QR chi tiết từng kiện hàng (đầy đủ Part, Size/Qty, PO, NCC, Kho/Bin). */
  printDetail(): void {
    this.printMode.set('detail');
    this.printedAt = new Date();
    void waitForPrintImages().then(() => window.print());
  }

  private act(request: ReturnType<PurchaseOrdersService['submit']>, message: string): void {
    this.working.set(true);

    request.subscribe({
      next: (updated) => {
        this.working.set(false);
        this.order.set(updated);
        this.notifications.success(message);
        this.loadPackages();
        this.followCancellation(updated);
      },
      error: (error: unknown) => {
        this.working.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }

  private load(): void {
    this.loading.set(true);

    this.orders.get(this.id()).subscribe({
      next: (order) => {
        this.order.set(order);
        this.loading.set(false);
        this.loadPackages();
        this.followCancellation(order);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.notifications.error(toApiError(error).message);
      },
    });
  }

  /** Đơn đang chờ kho trả lời thì tự cập nhật khi có kết quả. */
  private followCancellation(order: PurchaseOrder): void {
    if (order.status !== 'CancelRequested') {
      return;
    }

    waitUntil(() => this.orders.get(order.id), (o) => o.status !== 'CancelRequested')
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((settled) => {
        if (this.id() === settled.id) {
          this.order.set(settled);
          this.loadPackages();
        }
      });
  }

  private loadPackages(): void {
    this.orders.getPackages(this.id()).subscribe({
      next: (packages) => this.packages.set(packages),
      error: () => this.packages.set([]),
    });
  }
}
