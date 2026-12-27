import { Component, computed, inject } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';

/** Trang chào tạm thay Dashboard cho tới khi Reporting service có mặt (Phase 4). */
@Component({
  selector: 'app-home',
  template: `
    <section class="home">
      <h1>Welcome, {{ name() }}</h1>
      <p>
        This is the microservice version. Purchasing, inbound, outbound, inventory, budgets, master data and user
        management are ready to use from the menu; the other modules will appear as they are moved over.
      </p>
    </section>
  `,
  styles: `
    .home {
      max-width: 640px;
      padding: 24px;
    }
  `,
})
export class HomePage {
  private readonly auth = inject(AuthService);
  readonly name = computed(() => this.auth.user()?.fullName ?? '');
}
