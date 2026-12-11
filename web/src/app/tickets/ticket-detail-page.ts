import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, linkedSignal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { problemMessage } from '../api/api-errors';
import { TicketsService } from '../api/tickets.service';
import { ClassificationBadges } from './classification-badges';
import { FollowUpsList } from './follow-ups';
import { ReplyPanel } from './reply-panel';
import { CostRefresh, TicketCost } from './ticket-cost';
import { TicketStatusBadge } from './ticket-status';
import { GeneratedSummary, TicketSummaryBox } from './ticket-summary';

@Component({
  selector: 'app-ticket-detail-page',
  imports: [RouterLink, DatePipe, TicketStatusBadge, TicketSummaryBox, ClassificationBadges, ReplyPanel, FollowUpsList, TicketCost],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="back" routerLink="/tickets">← All tickets</a>
    @if (ticket.isLoading() && !ticket.hasValue()) {
      <p class="loading" role="status">Loading ticket…</p>
    } @else if (ticket.error()) {
      <div class="error" role="alert">
        @if (notFound()) {
          <p>Ticket not found.</p>
        } @else {
          <p>Couldn't load this ticket.</p>
          <button type="button" (click)="ticket.reload()">Try again</button>
        }
      </div>
    } @else if (ticket.hasValue()) {
      @let t = ticket.value();
      <h1><span class="number">{{ t.number }}</span> {{ t.subject }}</h1>
      <dl class="meta">
        <div><dt>Status</dt><dd><app-ticket-status [status]="t.status" /></dd></div>
        <div><dt>Customer</dt><dd>{{ t.customerName }}</dd></div>
        <div><dt>Order</dt><dd class="order">{{ t.orderNumber ?? 'None' }}</dd></div>
        <div><dt>Created</dt><dd><time [attr.datetime]="t.createdAt">{{ t.createdAt | date: 'medium' }}</time></dd></div>
      </dl>
      <p class="body">{{ t.body }}</p>

      <section class="slot summary" aria-labelledby="summary-heading">
        <app-ticket-summary [ticketId]="t.id" [summary]="t.summary" (generated)="showSummary($event)" (finished)="usageChanged(1)" />
      </section>

      <section class="slot cost" aria-labelledby="cost-heading">
        <app-ticket-cost [ticketId]="t.id" [refresh]="usageRefresh()" />
      </section>

      <section class="slot classification" aria-labelledby="classification-heading">
        <h2 id="classification-heading">Classification</h2>
        @let c = t.classification;
        @if (c.status === 'NotRun') {
          <p class="empty">Not classified yet.</p>
        } @else {
          <p>
            <app-classification-badges [status]="c.status" [category]="c.category" [priority]="c.priority" [reason]="c.reason" />
          </p>
          @if (c.reason) {
            <p class="reason">{{ c.reason }}</p>
          } @else if (c.status === 'NeedsManual') {
            <p class="reason">The model's answer couldn't be used twice in a row, so this ticket needs a person to classify it.</p>
          }
          <p class="provenance">{{ c.promptVersion }} · <time [attr.datetime]="c.classifiedAt">{{ c.classifiedAt | date: 'medium' }}</time></p>
        }
        <div class="actions">
          <button type="button" class="classify" (click)="classify(t.id)" [disabled]="classifying()">
            {{ c.status === 'NotRun' ? 'Classify' : 'Reclassify' }}
          </button>
          @if (classifying()) {
            <span class="loading" role="status">Classifying…</span>
          }
        </div>
        @if (classifyError(); as message) {
          <p class="error" role="alert">{{ message }}</p>
        }
      </section>

      <section class="slot reply" aria-labelledby="reply-heading">
        <h2 id="reply-heading">Suggested reply</h2>
        <app-reply-panel #reply [ticketId]="t.id" (followUpsChanged)="followUps.reload()" (runEnded)="usageChanged($event)" />
      </section>

      <section class="slot follow-ups" aria-labelledby="follow-ups-heading">
        <app-follow-ups #followUps [ticketId]="t.id" [shownInReply]="reply.shownProposals()" />
      </section>
    }
  `,
  styles: `
    .back { display: inline-block; margin-bottom: 1rem; color: var(--link); }
    /* Wide screens keep the list beside the ticket, so there is nothing to go back to */
    @media (min-width: 900px) { .back { display: none; } }
    h1 { margin: 0 0 1rem; font-size: 1.5rem; }
    h1 .number { color: var(--muted); font-weight: 500; margin-right: 0.25rem; }
    .meta { display: flex; flex-wrap: wrap; gap: 0.75rem 2rem; margin: 0 0 1.25rem; }
    .meta dt { font-size: 0.75rem; text-transform: uppercase; letter-spacing: 0.04em; color: var(--muted); }
    .meta dd { margin: 0.125rem 0 0; }
    .body { white-space: pre-wrap; line-height: 1.5; padding: 1rem; background: var(--surface); border-radius: 6px; }
    .slot { margin-top: 1.5rem; padding-top: 0.75rem; border-top: 1px solid var(--border); }
    .slot h2 { font-size: 1rem; margin: 0 0 0.5rem; }
    .loading, .empty { color: var(--muted); }
    .error { color: var(--danger); }
    .reason { margin: 0.25rem 0; }
    .provenance { margin: 0.25rem 0; font-size: 0.75rem; color: var(--muted); }
    .actions { display: flex; align-items: center; gap: 0.75rem; margin-top: 0.5rem; }
  `,
})
export class TicketDetailPage {
  /** Route parameter, bound by `withComponentInputBinding()`. */
  readonly id = input<string>();

  private readonly tickets = inject(TicketsService);

  protected readonly ticket = this.tickets.get(this.id);

  /** Changes whenever a model call for this ticket ends, so the cost readout reads its rows again. Another ticket starts with none. */
  protected readonly usageRefresh = linkedSignal<string | undefined, CostRefresh | undefined>({ source: this.id, computation: () => undefined });

  /** `calls` is how many model calls ended: a summary or a classification is one, a reply says how many it made. */
  protected usageChanged(calls: number): void {
    this.usageRefresh.set({ calls });
  }

  // The router reuses this page when only the id changes, so what belongs to one ticket starts over with the next
  protected readonly classifying = linkedSignal<string | undefined, boolean>({ source: this.id, computation: () => false });
  protected readonly classifyError = linkedSignal<string | undefined, string | null>({ source: this.id, computation: () => null });
  private classifyRequest: Subscription | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.cancelClassify());
    effect(() => {
      this.id();
      // The old ticket's request is cancelled, so its result or failure never reaches the new one
      untracked(() => this.cancelClassify());
    });
  }

  private cancelClassify(): void {
    if (this.classifyRequest && !this.classifyRequest.closed) {
      this.classifyRequest.unsubscribe();
      // The server may have saved the result anyway, so the list could show old badges
      this.tickets.listStale.update((n) => n + 1);
    }
  }

  /** One request at a time: the button is disabled while it runs. A failure leaves the saved classification on screen. */
  protected classify(ticketId: number): void {
    if (this.classifying()) {
      return;
    }

    // The id can change before the effect cancels the request, so a late answer checks it still belongs here
    const forId = this.id();
    this.classifying.set(true);
    this.classifyError.set(null);
    this.classifyRequest = this.tickets.classify(ticketId).subscribe({
      next: (classification) => {
        if (this.id() !== forId) {
          return;
        }

        this.ticket.update((t) => (t?.id === ticketId ? { ...t, classification } : t));
        this.classifying.set(false);
        this.usageChanged(1);
      },
      error: (error: unknown) => {
        if (this.id() !== forId) {
          return;
        }

        this.classifyError.set(errorMessage(error));
        this.classifying.set(false);
        // A failed call writes a usage row too
        this.usageChanged(1);
      },
    });
  }

  protected readonly notFound = computed(() => {
    const error = this.ticket.error();
    return error instanceof HttpErrorResponse && error.status === 404;
  });

  /** Shows a summary the server just saved, unless the page has moved on to another ticket since it was asked for. */
  protected showSummary({ ticketId, summary }: GeneratedSummary): void {
    this.ticket.update((t) => (t?.id === ticketId ? { ...t, summary } : t));
  }
}

/** The problem details' text from the API, which never carries provider text, or a generic message. */
function errorMessage(error: unknown): string {
  const message = problemMessage(error);
  return message ? `Couldn't classify this ticket: ${message}` : "Couldn't classify this ticket. Try again in a moment.";
}
