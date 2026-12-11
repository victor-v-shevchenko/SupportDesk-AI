import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FollowUpTask, ProposalStatus } from '../api/follow-ups.models';
import { FollowUpsService } from '../api/follow-ups.service';
import { ProposalPayload } from '../api/replies.models';

/**
 * A follow-up task the model proposed: title, notes, due date and a Confirm button. Only Confirm creates the task
 * (PLAN.md 10); confirming twice is safe, since the server returns the same task. An expired proposal can't be confirmed.
 */
@Component({
  selector: 'app-proposal-card',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p class="label">Proposed follow-up</p>
    <h3 class="title">{{ proposal().title }}</h3>
    @if (proposal().notes) {
      <p class="notes">{{ proposal().notes }}</p>
    }
    <p class="due">
      @if (proposal().dueDate; as due) {
        Due <time [attr.datetime]="due">{{ due | date: 'mediumDate' : 'UTC' }}</time>
      } @else {
        No due date
      }
    </p>
    @switch (state()) {
      @case ('Confirmed') {
        <p class="confirmed" role="status">Task created.</p>
      }
      @case ('Expired') {
        <p class="expired">This proposal has expired and can't be confirmed.</p>
      }
      @default {
        <button type="button" class="confirm" (click)="confirm()" [disabled]="confirming()">{{ confirming() ? 'Confirming…' : 'Confirm' }}</button>
      }
    }
    @if (error(); as message) {
      <p class="error" role="alert">{{ message }}</p>
    }
  `,
  styles: `
    :host { display: block; padding: 0.75rem 1rem; border: 1px solid var(--border); border-left: 3px solid var(--warn-border); border-radius: 6px; background: var(--warn-bg); }
    .label { margin: 0; font-size: 0.7rem; text-transform: uppercase; letter-spacing: 0.04em; color: var(--warn-fg); }
    .title { margin: 0.25rem 0; font-size: 0.95rem; }
    .notes { margin: 0.25rem 0; white-space: pre-wrap; }
    .due { margin: 0.25rem 0 0.5rem; font-size: 0.85rem; color: var(--muted); }
    .confirmed { margin: 0; color: var(--ok-fg); font-weight: 600; }
    .expired { margin: 0; color: var(--muted); }
    .error { margin: 0.5rem 0 0; color: var(--danger); }
  `,
})
export class ProposalCard {
  readonly proposal = input.required<ProposalPayload>();
  /** The status the server last reported; a proposal straight from the reply stream is pending. */
  readonly status = input<ProposalStatus>('Pending');
  readonly confirmed = output<FollowUpTask>();
  /** Confirming found the proposal expired or deleted, so a list loaded earlier that still has it as pending is out of date. */
  readonly gone = output<void>();

  private readonly followUps = inject(FollowUpsService);
  /** Follows the input, and moves on when this card confirms the proposal or finds it expired. */
  protected readonly state = linkedSignal(() => this.status());
  protected readonly confirming = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly canConfirm = computed(() => this.state() === 'Pending' && !this.confirming());

  async confirm(): Promise<void> {
    if (!this.canConfirm()) {
      return;
    }

    this.confirming.set(true);
    this.error.set(null);
    try {
      const task = await this.followUps.confirm(this.proposal().id);
      this.state.set('Confirmed');
      this.confirmed.emit(task);
    } catch (error) {
      const status = error instanceof HttpErrorResponse ? error.status : undefined;
      if (status === 409) {
        this.state.set('Expired');
      } else {
        this.error.set(status === 404 ? 'This proposal no longer exists.' : "Couldn't confirm the task. Try again.");
      }

      if (status === 409 || status === 404) {
        this.gone.emit();
      }
    } finally {
      this.confirming.set(false);
    }
  }
}
