import { useSession } from '../session/context';
import { Brand } from './Brand';
import { LanguageSwitcher } from './LanguageSwitcher';
import { SignOutButton } from './SignOutButton';

export function TopBar({ children }: { children?: React.ReactNode }) {
  const user = useSession();
  return (
    <header className="flex flex-wrap items-center gap-4 border-b border-slate-200 bg-white px-4 py-3">
      <Brand />
      <div className="flex min-w-0 flex-1 items-center gap-3">{children}</div>
      <LanguageSwitcher />
      <span className="text-sm text-slate-600" data-testid="user-name">
        {user.name}
      </span>
      <SignOutButton />
    </header>
  );
}
