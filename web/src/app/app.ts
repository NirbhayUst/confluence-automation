import { DOCUMENT } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

const THEME_KEY = 'rs-theme';

// Header with navigation and a light/dark toggle. The choice is remembered in this browser only.
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  private readonly doc = inject(DOCUMENT);

  protected readonly dark = signal(this.currentlyDark());

  constructor() {
    const stored = this.readStoredTheme();
    if (stored) {
      this.doc.documentElement.dataset['theme'] = stored;
      this.dark.set(stored === 'dark');
    }
  }

  protected toggleTheme(): void {
    const next = this.dark() ? 'light' : 'dark';
    this.doc.documentElement.dataset['theme'] = next;
    this.dark.set(next === 'dark');
    this.storeTheme(next);
  }

  private currentlyDark(): boolean {
    const explicit = this.doc.documentElement.dataset['theme'];
    if (explicit) {
      return explicit === 'dark';
    }
    return this.doc.defaultView?.matchMedia?.('(prefers-color-scheme: dark)').matches ?? false;
  }

  private readStoredTheme(): 'light' | 'dark' | null {
    try {
      const value = localStorage.getItem(THEME_KEY);
      return value === 'light' || value === 'dark' ? value : null;
    } catch {
      return null; // Storage can be blocked; the page still works with the system theme.
    }
  }

  private storeTheme(value: 'light' | 'dark'): void {
    try {
      localStorage.setItem(THEME_KEY, value);
    } catch {
      // Ignored: the choice then lasts for this page view only.
    }
  }
}
