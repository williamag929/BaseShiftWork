import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ConfirmService } from './confirm.service';

describe('ConfirmService', () => {
  let confirms: ConfirmService;
  let answers: boolean[];
  let opener: HTMLButtonElement;

  const dialog = () => document.querySelector<HTMLDialogElement>('app-confirm-dialog dialog');
  const button = (which: 'yes' | 'no') => dialog()!.querySelector<HTMLButtonElement>(`[data-answer="${which}"]`)!;
  const ask = () => confirms.ask({ message: 'Delete this shift?', confirm: 'Delete shift', danger: true }).subscribe((a) => answers.push(a));

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([{ path: 'elsewhere', children: [] }])] });
    confirms = TestBed.inject(ConfirmService);
    answers = [];
    opener = document.body.appendChild(document.createElement('button'));
    opener.focus();
  });
  afterEach(() => {
    document.querySelectorAll('app-confirm-dialog').forEach((e) => e.remove());
    opener.remove();
  });

  it('is a modal dialog that says the question, with a verb on each button', () => {
    ask();
    expect(dialog()!.matches(':modal')).toBeTrue();
    expect(dialog()!.textContent).toContain('Delete this shift?');
    expect(button('yes').textContent!.trim()).toBe('Delete shift');
    expect(button('no').textContent!.trim()).toBe('Cancel');
    expect(dialog()!.getAttribute('aria-labelledby')).toBeTruthy();
  });

  it('starts on the button that changes nothing', () => {
    ask();
    expect(document.activeElement).toBe(button('no'));
  });

  it('answers yes once, closes and gives the focus back', () => {
    ask();
    const yes = button('yes');
    yes.click();
    yes.click();
    expect(answers).toEqual([true]);
    expect(dialog()).toBeNull();
    expect(document.activeElement).toBe(opener);
  });

  it('answers no on the other button', () => {
    ask();
    button('no').click();
    expect(answers).toEqual([false]);
    expect(dialog()).toBeNull();
  });

  it('answers no on Escape, and the key goes no further', () => {
    ask();
    let reached = false;
    const listen = () => (reached = true);
    document.addEventListener('keydown', listen);
    button('no').dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    dialog()!.dispatchEvent(new Event('cancel', { cancelable: true }));
    document.removeEventListener('keydown', listen);
    expect(reached).toBeFalse();
    expect(answers).toEqual([false]);
    expect(dialog()).toBeNull();
  });

  it('does not stack a second question on the first', () => {
    ask();
    ask();
    expect(document.querySelectorAll('app-confirm-dialog').length).toBe(1);
    expect(answers).toEqual([false]);
    button('yes').click();
    expect(answers).toEqual([false, true]);
  });

  it('answers no when the page changes', async () => {
    ask();
    await TestBed.inject(Router).navigateByUrl('/elsewhere');
    expect(answers).toEqual([false]);
    expect(dialog()).toBeNull();
  });

  it('answers no when it is dismissed, and nothing happens with none open', () => {
    confirms.dismiss();
    ask();
    confirms.dismiss();
    expect(answers).toEqual([false]);
    expect(dialog()).toBeNull();
  });
});
