export type EmailStatus = 'Pending' | 'Sent' | 'Failed' | 'Dead';

export const EmailStatusInfo: Record<
  EmailStatus,
  { label: string; tone: 'neutral' | 'pending' | 'ok' | 'bad'; hint: string }
> = {
  Pending: {
    label: 'Pending',
    tone: 'pending',
    hint: 'Queued for delivery; the background job will send it on the next cycle.',
  },
  Sent: {
    label: 'Sent',
    tone: 'ok',
    hint: 'Accepted by the SMTP server.',
  },
  Failed: {
    label: 'Failed',
    tone: 'bad',
    hint: 'Delivery failed with retries remaining; the background job will retry.',
  },
  Dead: {
    label: 'Dead Letter',
    tone: 'bad',
    hint: 'No retries remaining. Fix the underlying issue and resend manually.',
  },
};

export interface EmailNotification {
  id: number;
  eventType: string;
  eventLabel: string;
  entityType: string;
  entityId: number | null;
  referenceNo: string | null;
  toAddresses: string;
  subject: string;
  status: EmailStatus;
  attemptCount: number;
  maxAttempts: number;
  nextAttemptAt: string | null;
  lastError: string | null;
  sentAt: string | null;
  createdAt: string;
}

export interface EmailNotificationDetail {
  summary: EmailNotification;
  bodyHtml: string;
}

export interface EmailStatusCount {
  status: EmailStatus;
  count: number;
}

export interface EmailFilterInput {
  status?: EmailStatus | null;
  eventType?: string | null;
  entityType?: string | null;
  entityId?: number | null;
}
