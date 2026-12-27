import { HttpClient } from '@angular/common/http';
import { Component, OnDestroy, effect, inject, input, signal } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { environment } from '../../../../environments/environment';

/**
 * QR code image for a document or package code (spec 6.1).
 *
 * Loaded via HttpClient instead of a direct `src` URL because the QR endpoint
 * requires a Bearer token, which `<img>` tags cannot send in headers. Putting
 * the token in a query string would leak it into server logs and browser history.
 */
@Component({
  selector: 'app-qr-code',
  imports: [MatIconModule],
  template: `
    <figure class="qr">
      @if (dataUrl(); as url) {
        <img class="qr__image" [src]="url" [alt]="'QR Code ' + payload()" [style.width.px]="size()" />
      } @else {
        <div class="qr__placeholder" [style.width.px]="size()" [style.height.px]="size()">
          <mat-icon>qr_code_2</mat-icon>
        </div>
      }
      @if (showCaption()) {
        <figcaption class="qr__caption">{{ payload() }}</figcaption>
      }
    </figure>
  `,
  styles: `
    .qr {
      margin: 0;
      display: inline-flex;
      flex-direction: column;
      align-items: center;
      gap: 6px;
    }

    .qr__image {
      display: block;
      image-rendering: pixelated;
    }

    .qr__placeholder {
      display: grid;
      place-items: center;
      background: rgba(0, 0, 0, 0.05);
      border-radius: 8px;
      color: rgba(0, 0, 0, 0.3);
    }

    .qr__caption {
      font-family: 'Roboto Mono', monospace;
      font-size: 12px;
      letter-spacing: 0.5px;
    }
  `,
})
export class QrCode implements OnDestroy {
  private readonly http = inject(HttpClient);

  readonly payload = input.required<string>();
  readonly size = input(128);
  readonly showCaption = input(true);

  protected readonly dataUrl = signal<string | null>(null);

  private objectUrl: string | null = null;

  constructor() {
    effect(() => {
      const payload = this.payload();

      this.revoke();

      this.http
        .get(`${environment.apiBaseUrl}/qr/${encodeURIComponent(payload)}`, {
          responseType: 'blob',
        })
        .subscribe({
          next: (blob) => {
            this.objectUrl = URL.createObjectURL(blob);
            this.dataUrl.set(this.objectUrl);
          },
          error: () => this.dataUrl.set(null),
        });
    });
  }

  private revoke(): void {
    if (this.objectUrl) {
      URL.revokeObjectURL(this.objectUrl);
      this.objectUrl = null;
    }

    this.dataUrl.set(null);
  }

  ngOnDestroy(): void {
    this.revoke();
  }
}
