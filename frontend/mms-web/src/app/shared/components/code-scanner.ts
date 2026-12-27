import {
  Component,
  ElementRef,
  HostListener,
  OnDestroy,
  afterNextRender,
  effect,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { NotificationService } from '../../core/services/notification.service';

/**
 * Ô quét mã dùng chung cho Request QR và mã kiện.
 *
 * Ô gõ tay luôn hiện, không nấp sau nút "nhập thủ công" (spec 15.2): camera
 * trong kho hỏng vì đủ thứ lý do — tem mờ, kiện dựng ngược, thiếu sáng — và khi
 * đó người lấy hàng vẫn phải làm việc được. Camera là đường nhanh, không phải
 * đường duy nhất.
 *
 * Máy quét cầm tay (PDA Android, súng quét USB/Bluetooth) gửi mã như gõ bàn phím
 * rất nhanh rồi Enter ("keyboard wedge"). Ô này vì thế:
 * - tự lấy focus khi mở màn và lấy lại sau mỗi lần gửi, để bóp cò là mã vào ô;
 * - nếu focus đang ở ngoài mọi ô nhập (vừa bấm nút, cuộn trang), vẫn gom các
 *   phím gõ dồn dập rồi Enter thành một mã, không để mã rơi mất.
 */
@Component({
  selector: 'app-code-scanner',
  imports: [FormsModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatIconModule],
  template: `
    <div class="scanner">
      <div class="scanner__manual">
        <mat-form-field appearance="outline" class="scanner__field">
          <mat-label>{{ label() }}</mat-label>
          <input
            #codeInput
            matInput
            [(ngModel)]="code"
            [placeholder]="placeholder()"
            [disabled]="disabled()"
            (keyup.enter)="submit()"
            autocomplete="off"
            autocapitalize="characters"
            spellcheck="false"
            enterkeyhint="go"
          />
        </mat-form-field>

        <button
          mat-flat-button
          color="primary"
          class="scanner__go"
          [disabled]="disabled() || !code.trim()"
          (click)="submit()"
        >
          <mat-icon>check</mat-icon>
          {{ submitLabel() }}
        </button>
      </div>

      @if (allowCamera()) {
        <button mat-stroked-button class="scanner__camera-toggle" [disabled]="disabled()" (click)="toggleCamera()">
          <mat-icon>{{ cameraOn() ? 'videocam_off' : 'photo_camera' }}</mat-icon>
          {{ cameraOn() ? 'Turn Off Camera' : 'Scan with Camera' }}
        </button>
      }

      @if (cameraOn()) {
        <div class="scanner__camera">
          <video #preview class="scanner__video" muted playsinline></video>
          <p class="scanner__hint">Point the camera at the QR code.</p>
        </div>
      }
    </div>
  `,
  styles: `
    .scanner {
      display: flex;
      flex-direction: column;
      gap: 12px;
    }

    .scanner__manual {
      display: flex;
      gap: 12px;
      align-items: flex-start;
    }

    .scanner__field {
      flex: 1;
      font-size: 20px;
    }

    .scanner__go {
      height: 56px;
      min-width: 128px;
      font-size: 16px;
    }

    .scanner__camera-toggle {
      height: 48px;
      align-self: flex-start;
    }

    /* Máy quét cầm tay: ô mã chiếm hết bề ngang, nút gửi đủ rộng cho ngón tay. */
    @media (max-width: 599px) {
      .scanner__manual {
        gap: 8px;
      }
      .scanner__field {
        min-width: 0;
        font-size: 18px;
      }
      .scanner__go {
        min-width: 88px;
        padding-inline: 12px;
      }
      .scanner__camera-toggle {
        align-self: stretch;
      }
    }

    .scanner__camera {
      border-radius: 12px;
      overflow: hidden;
      background: #000;
    }

    .scanner__video {
      width: 100%;
      max-height: 320px;
      object-fit: cover;
      display: block;
    }

    .scanner__hint {
      margin: 0;
      padding: 8px 12px;
      color: #fff;
      font-size: 14px;
      text-align: center;
    }
  `,
})
export class CodeScanner implements OnDestroy {
  private readonly notifications = inject(NotificationService);

  readonly label = input('Code');
  readonly placeholder = input('');
  readonly submitLabel = input('Confirm');
  readonly disabled = input(false);
  readonly clearOnSubmit = input(true);

  /** Tự lấy focus khi mở màn và sau mỗi lần gửi (tắt khi ô này không phải việc chính của màn). */
  readonly autoFocus = input(true);

  /** Tắt ở màn PC: máy bàn không có camera, chỉ gõ tay hoặc súng quét USB. */
  readonly allowCamera = input(true);

  readonly scanned = output<string>();

  protected code = '';
  protected readonly cameraOn = signal(false);

  private readonly preview = viewChild<ElementRef<HTMLVideoElement>>('preview');
  private readonly codeInput = viewChild<ElementRef<HTMLInputElement>>('codeInput');
  private controls: { stop: () => void } | null = null;

  /** Đánh số mỗi lần bật camera, để biết lần bật nào đã bị hủy giữa chừng. */
  private startToken = 0;

  /** Bộ đệm phím gõ dồn dập từ máy quét khi focus không nằm trong ô nào. */
  private wedgeBuffer = '';
  private wedgeLastAt = 0;

  constructor() {
    afterNextRender(() => this.focusInput());
    // Hết bận (API trả về) thì trả focus về ô mã cho lần quét kế tiếp.
    effect(() => {
      if (!this.disabled()) {
        setTimeout(() => this.focusInput(), 0);
      }
    });
  }

  /**
   * Keyboard wedge: máy quét "gõ" mã với khoảng cách giữa hai phím dưới ~50 ms
   * rồi Enter. Chỉ gom khi focus không nằm trong ô nhập nào khác, để không
   * cướp chữ của người đang gõ số lượng.
   */
  @HostListener('document:keydown', ['$event'])
  protected onDocumentKeydown(event: KeyboardEvent): void {
    if (this.disabled() || isEditable(event.target)) {
      return;
    }

    const now = Date.now();
    if (now - this.wedgeLastAt > 120) {
      this.wedgeBuffer = '';
    }
    this.wedgeLastAt = now;

    if (event.key === 'Enter') {
      const value = this.wedgeBuffer.trim().toUpperCase();
      this.wedgeBuffer = '';
      if (value.length >= 3) {
        event.preventDefault();
        this.scanned.emit(value);
        this.focusInput();
      }
      return;
    }

    if (event.key.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey) {
      this.wedgeBuffer += event.key;
    }
  }

  protected submit(): void {
    const value = this.code.trim().toUpperCase();

    if (!value) {
      return;
    }

    if (this.clearOnSubmit()) {
      this.code = '';
    }

    this.scanned.emit(value);
    this.focusInput();
  }

  private focusInput(): void {
    if (!this.autoFocus() || this.cameraOn()) {
      return;
    }
    const active = document.activeElement;
    // Người dùng đang ở một ô khác (số lượng lẻ, lý do...) thì không giành focus.
    if (active && active !== document.body && isEditable(active) && active !== this.codeInput()?.nativeElement) {
      return;
    }
    this.codeInput()?.nativeElement.focus({ preventScroll: true });
  }

  protected async toggleCamera(): Promise<void> {
    if (this.cameraOn()) {
      this.stopCamera();
      return;
    }

    this.cameraOn.set(true);
    const token = ++this.startToken;

    try {
      // Nạp động: thư viện giải mã nặng hơn cả màn hình này, và phần lớn phiên
      // làm việc dùng súng quét hoặc gõ tay nên không bao giờ cần tới nó.
      const { BrowserMultiFormatReader } = await import('@zxing/browser');
      const reader = new BrowserMultiFormatReader();

      // Phải CHỜ thẻ <video> chứ không được đọc ngay. Nó nằm trong
      // @if (cameraOn()) nên chỉ có mặt sau khi Angular vẽ lại, mà set tín hiệu
      // ở trên mới chỉ hẹn vẽ. Lần bật đầu tiên dòng import bên trên còn phải
      // tải chunk qua mạng nên tình cờ đủ chậm để khung hình kịp vẽ; từ lần thứ
      // hai chunk đã nằm trong cache, await resolve ngay trong microtask và thẻ
      // video vẫn chưa tồn tại — camera im lìm không bật được nữa.
      const video = await this.waitForPreview();

      if (!video) {
        this.cameraOn.set(false);
        this.notifications.error('Unable to open camera. Please enter the code manually above.');
        return;
      }

      // Bấm tắt ngay trong lúc chờ vẽ thì dừng ở đây, đừng xin camera rồi mới
      // phát hiện là thừa.
      if (token !== this.startToken || !this.cameraOn()) {
        return;
      }

      // Xin camera sau: mặc định của trình duyệt trên điện thoại là camera
      // trước, chĩa thẳng vào mặt người quét. 'ideal' chứ không phải 'exact'
      // để máy tính bàn chỉ có webcam vẫn mở được bình thường.
      const controls = await reader.decodeFromConstraints(
        { video: { facingMode: { ideal: 'environment' } } },
        video,
        (result) => {
          if (!result) {
            return;
          }

          const text = result.getText().trim().toUpperCase();

          if (text) {
            this.stopCamera();
            this.scanned.emit(text);
          }
        },
      );

      // Callback trên chạy ngay khi giải mã xong, tức là có thể chạy TRƯỚC khi
      // promise này resolve. Khi đó stopCamera() gặp this.controls vẫn còn null
      // nên không tắt được gì: camera cứ chạy tiếp trong khi nút đã quay về
      // "Scan with Camera", và lần bấm sau xin một luồng thứ hai trên thiết bị
      // đang bận nên trình duyệt từ chối. Vì vậy nhận controls xong phải hỏi
      // lại: phiên này còn hiệu lực không, nếu không thì tắt ngay.
      if (token !== this.startToken || !this.cameraOn()) {
        controls.stop();
        return;
      }

      this.controls = controls;
    } catch {
      this.cameraOn.set(false);
      this.notifications.error('Unable to open camera. Please enter the code manually above.');
    }
  }

  /**
   * Chờ Angular vẽ xong thẻ <video>, tối đa 1 giây.
   *
   * Dò theo từng khung hình thay vì gọi afterNextRender: nếu khung hình đã vẽ
   * xong trước khi tới đây thì afterNextRender nằm chờ một lần vẽ nữa có thể
   * không bao giờ đến, treo luôn nút bấm. Có hạn thời gian để trường hợp hỏng
   * thật còn báo được lỗi ra màn hình thay vì đứng im.
   */
  private waitForPreview(): Promise<HTMLVideoElement | null> {
    const existing = this.preview()?.nativeElement;

    if (existing) {
      return Promise.resolve(existing);
    }

    return new Promise((resolve) => {
      const deadline = performance.now() + 1000;

      const look = (): void => {
        const video = this.preview()?.nativeElement;

        if (video || performance.now() > deadline) {
          resolve(video ?? null);
          return;
        }

        requestAnimationFrame(look);
      };

      requestAnimationFrame(look);
    });
  }

  private stopCamera(): void {
    // Tăng token để một lần bật đang dở dang biết là nó đã bị hủy và tự tắt
    // cái controls nó nhận được, thay vì để camera chạy mồ côi.
    this.startToken++;
    this.controls?.stop();
    this.controls = null;
    this.cameraOn.set(false);
  }

  ngOnDestroy(): void {
    this.stopCamera();
  }
}

function isEditable(target: EventTarget | Element | null): boolean {
  if (!(target instanceof HTMLElement)) {
    return false;
  }
  const tag = target.tagName;
  return tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || target.isContentEditable;
}
