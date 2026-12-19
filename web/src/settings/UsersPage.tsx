// Ayarlar → Kullanıcılar — spec 0024 Req 1–9, mockup 0024. Yalnız Sahip; kurallar (kendini değiştirme, son sahip,
// e-posta kullanılamıyor, iyimser kilit) ve iletiler sunucuda. Davet bağlantısı yalnız oluşturma/yenileme yanıtında
// görünür; kopyalanır, saklanmaz. Spec 0038 Req 10: başlığın altında Ayarlar sekmeleri.
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import type { InvitationLink, Role, UserListItem } from '../api/client';
import { ROLE_LABELS } from '../shell/AppShell';
import { SettingsTabs } from './SettingsTabs';
import {
  changeRole,
  deactivateUser,
  formatExpiry,
  invitationUrl,
  inviteUser,
  listUsers,
  reactivateUser,
  renewInvitation,
  revokeInvitation,
  SAVE_ERROR_MESSAGE,
  type Outcome,
} from './useUsers';

const ROLES: Role[] = ['owner', 'sales', 'finance', 'viewer'];

export const STATUS_LABELS: Record<UserListItem['status'], string> = {
  active: 'Etkin',
  pending: 'Davet bekliyor',
  expired: 'Davet süresi doldu',
  inactive: 'Erişim kapalı',
};

export const FORBIDDEN_NOTE = 'Kullanıcıları yalnız şirket sahibi yönetebilir.';

type Panel =
  | { kind: 'none' }
  | { kind: 'invite' }
  | { kind: 'link'; name: string; link: InvitationLink }
  | { kind: 'row'; id: string };

type ListState =
  | { status: 'loading' }
  | { status: 'error' }
  | { status: 'forbidden' }
  | { status: 'ready'; users: UserListItem[] };

function messageOf<T>(result: Outcome<T>): string | undefined {
  if (result.kind === 'ok') return undefined;
  if (result.kind === 'invalid') return Object.values(result.fields).flat().join(' ');
  if (result.kind === 'conflict') return result.message;
  return SAVE_ERROR_MESSAGE;
}

export function UsersPage({ role }: { role: Role | undefined }) {
  const [state, setState] = useState<ListState>({ status: 'loading' });
  const [panel, setPanel] = useState<Panel>({ kind: 'none' });
  const [notice, setNotice] = useState<string | undefined>(undefined);

  const load = useCallback(() => {
    void listUsers().then((result) => {
      if (result === 'forbidden') setState({ status: 'forbidden' });
      else if (result === 'error') setState({ status: 'error' });
      else setState({ status: 'ready', users: result });
    });
  }, []);

  useEffect(() => {
    load();
  }, [load]);

  const users = state.status === 'ready' ? state.users : [];
  const selected = panel.kind === 'row' ? users.find((user) => user.id === panel.id) : undefined;
  const panelOpen = panel.kind === 'invite' || panel.kind === 'link' || selected !== undefined;

  const close = () => {
    setPanel({ kind: 'none' });
    setNotice(undefined);
  };

  /** Değişiklik sonrası: liste yenilenir; çakışmada ileti panelde kalır. */
  const afterChange = (result: Outcome<unknown>, closeOnSuccess: boolean) => {
    load();
    if (result.kind === 'ok') {
      setNotice(undefined);
      if (closeOnSuccess) setPanel({ kind: 'none' });
    } else setNotice(messageOf(result));
  };

  let body;
  if (state.status === 'loading') {
    body = <div className="sk-skeleton us-skeleton" aria-busy="true" />;
  } else if (state.status === 'error') {
    body = (
      <div className="cs-alert cs-alert-danger" role="alert">
        Kullanıcılar yüklenemedi. Bağlantınızı kontrol edip tekrar deneyin.{' '}
        <button className="sk-btn" type="button" onClick={load}>
          Yeniden dene
        </button>
      </div>
    );
  } else if (state.status === 'forbidden') {
    body = <p className="cs-note">{FORBIDDEN_NOTE}</p>;
  } else {
    body = (
      <>
        <div className="sk-table-wrap">
          <table className="sk-table">
            <caption className="cs-sr">Kullanıcılar</caption>
            <thead>
              <tr>
                <th scope="col">Ad</th>
                <th scope="col">E-posta</th>
                <th scope="col">Rol</th>
                <th scope="col">Durum</th>
              </tr>
            </thead>
            <tbody>
              {state.users.map((user) => {
                const isSelected = panel.kind === 'row' && panel.id === user.id;
                const open = () => {
                  setNotice(undefined);
                  setPanel({ kind: 'row', id: user.id });
                };
                return (
                  <tr
                    key={user.id}
                    tabIndex={0}
                    className={isSelected ? 'is-selected' : undefined}
                    aria-current={isSelected ? 'true' : undefined}
                    onClick={open}
                    onKeyDown={(event) => {
                      if (event.key === 'Enter' || event.key === ' ') {
                        event.preventDefault();
                        open();
                      }
                    }}
                  >
                    <td>
                      {user.fullName}
                      {user.isSelf && <span className="us-you"> (siz)</span>}
                    </td>
                    <td>{user.email}</td>
                    <td>{ROLE_LABELS[user.role]}</td>
                    <td>
                      <span className={`us-status us-${user.status}`}>
                        {STATUS_LABELS[user.status]}
                      </span>
                      {user.status === 'pending' && user.expiresAt != null && (
                        <span className="us-note">
                          {' '}
                          {formatExpiry(user.expiresAt)} tarihine kadar
                        </span>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
        {state.users.length === 1 && (
          <p className="us-note">
            Ekibinizi davet ederek başlayın: satış ve finans çalışanları kendi ekranlarında çalışır.
          </p>
        )}
      </>
    );
  }

  return (
    <main className="ct">
      <div className={panelOpen ? 'cs-split' : 'tg-single'}>
        <div className="cs-left">
          <div className="cs-head">
            <div>
              <div className="sk-kpi-eyebrow">Ayarlar</div>
              <h2>Kullanıcılar</h2>
              <div className="sk-cell-id">Ekibinizi davet edin, rollerini yönetin</div>
            </div>
            {/* VERIFY 0024 F-5: mockup düğmeyi yükleniyor ve hata durumlarında da gösterir; yetki notunda yok. */}
            {state.status !== 'forbidden' && (
              <div className="cs-tools">
                <button
                  className="sk-btn sk-btn-primary"
                  type="button"
                  onClick={() => {
                    setNotice(undefined);
                    setPanel({ kind: 'invite' });
                  }}
                >
                  Kullanıcı davet et
                </button>
              </div>
            )}
          </div>
          <SettingsTabs active="users" role={role} />
          {body}
        </div>
        {panel.kind === 'invite' && (
          <InvitePanel
            onClose={close}
            onInvited={(name, link) => {
              load();
              setPanel({ kind: 'link', name, link });
            }}
          />
        )}
        {panel.kind === 'link' && <LinkPanel name={panel.name} link={panel.link} onClose={close} />}
        {selected !== undefined && selected.isInvitation && (
          <InvitationPanel
            key={selected.id}
            invitation={selected}
            notice={notice}
            onClose={close}
            onRenew={async () => {
              const result = await renewInvitation(selected.id, selected.version);
              if (result.kind === 'ok') {
                load();
                setPanel({ kind: 'link', name: selected.fullName, link: result.value });
              } else afterChange(result, false);
            }}
            onRevoke={async () => {
              afterChange(await revokeInvitation(selected.id, selected.version), true);
            }}
          />
        )}
        {selected !== undefined && !selected.isInvitation && (
          <UserPanel
            key={`${selected.id}/${String(selected.version)}`}
            user={selected}
            notice={notice}
            onClose={close}
            onSaveRole={async (role) => {
              afterChange(await changeRole(selected.id, role, selected.version), false);
            }}
            onDeactivate={async () => {
              afterChange(await deactivateUser(selected.id, selected.version), false);
            }}
            onReactivate={async () => {
              afterChange(await reactivateUser(selected.id, selected.version), false);
            }}
          />
        )}
      </div>
    </main>
  );
}

function PanelShell({
  title,
  busy = false,
  onClose,
  children,
}: {
  title: string;
  busy?: boolean;
  onClose: () => void;
  children: React.ReactNode;
}) {
  const headingRef = useRef<HTMLHeadingElement>(null);
  useLayoutEffect(() => {
    headingRef.current?.focus();
  }, []);
  return (
    <aside className="cs-panel" aria-label={title} aria-busy={busy}>
      <div className="cs-panel-head">
        <h3 ref={headingRef} tabIndex={-1}>
          {title}
        </h3>
        <button className="cs-x" type="button" aria-label="Paneli kapat" onClick={onClose}>
          ×
        </button>
      </div>
      {children}
    </aside>
  );
}

function InvitePanel({
  onClose,
  onInvited,
}: {
  onClose: () => void;
  onInvited: (name: string, link: InvitationLink) => void;
}) {
  const [fullName, setFullName] = useState('');
  const [email, setEmail] = useState('');
  const [role, setRole] = useState<Role>('sales');
  const [saving, setSaving] = useState(false);
  const [fields, setFields] = useState<Record<string, string[]>>({});
  const [alert, setAlert] = useState<string | undefined>(undefined);

  async function submit() {
    if (saving) return;
    setSaving(true);
    setAlert(undefined);
    const result = await inviteUser(fullName, email, role);
    setSaving(false);
    if (result.kind === 'ok') {
      onInvited(fullName.trim(), result.value);
      return;
    }
    if (result.kind === 'invalid') setFields(result.fields);
    else {
      setFields({});
      setAlert(messageOf(result));
    }
  }

  const error = (name: string) => fields[name]?.join(' ');
  return (
    <PanelShell title="Kullanıcı davet et" busy={saving} onClose={onClose}>
      {saving ? (
        <p role="status">Davet oluşturuluyor…</p>
      ) : (
        <form
          className="us-form"
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            void submit();
          }}
        >
          {alert !== undefined && (
            <div className="cs-alert cs-alert-danger" role="alert">
              {alert}
            </div>
          )}
          <div className="fld">
            <label htmlFor="invite-name">Ad</label>
            <input
              id="invite-name"
              value={fullName}
              aria-invalid={error('fullName') !== undefined}
              aria-describedby={error('fullName') !== undefined ? 'invite-name-error' : undefined}
              onChange={(event) => {
                setFullName(event.target.value);
              }}
            />
            {error('fullName') !== undefined && (
              <span id="invite-name-error" className="us-err">
                {error('fullName')}
              </span>
            )}
          </div>
          <div className="fld">
            <label htmlFor="invite-email">E-posta</label>
            <input
              id="invite-email"
              type="email"
              value={email}
              aria-invalid={error('email') !== undefined}
              aria-describedby={error('email') !== undefined ? 'invite-email-error' : undefined}
              onChange={(event) => {
                setEmail(event.target.value);
              }}
            />
            {error('email') !== undefined && (
              <span id="invite-email-error" className="us-err">
                {error('email')}
              </span>
            )}
          </div>
          <div className="fld">
            <label htmlFor="invite-role">Rol</label>
            <select
              id="invite-role"
              value={role}
              onChange={(event) => {
                setRole(event.target.value as Role);
              }}
            >
              {ROLES.map((r) => (
                <option key={r} value={r}>
                  {ROLE_LABELS[r]}
                </option>
              ))}
            </select>
          </div>
          <p className="us-note">Bağlantıyı kişiye kendiniz iletirsiniz; 7 gün geçerlidir.</p>
          <div className="us-actions">
            <button className="sk-btn sk-btn-primary" type="submit">
              Davet et
            </button>
            <button className="sk-btn" type="button" onClick={onClose}>
              Vazgeç
            </button>
          </div>
        </form>
      )}
    </PanelShell>
  );
}

function LinkPanel({
  name,
  link,
  onClose,
}: {
  name: string;
  link: InvitationLink;
  onClose: () => void;
}) {
  const [copied, setCopied] = useState<'idle' | 'ok' | 'failed'>('idle');
  const url = invitationUrl(link.token);
  return (
    <PanelShell title={`${name} davet edildi`} onClose={onClose}>
      <p className="ix-ok" role="status">
        Davet hazır. Bağlantıyı {name} adlı kişiye iletin.
      </p>
      <p className="us-link" data-testid="invitation-link">
        {url}
      </p>
      <div className="us-actions">
        <button
          className="sk-btn sk-btn-primary"
          type="button"
          onClick={() => {
            void navigator.clipboard.writeText(url).then(
              () => {
                setCopied('ok');
              },
              () => {
                setCopied('failed');
              },
            );
          }}
        >
          Bağlantıyı kopyala
        </button>
        <button className="sk-btn" type="button" onClick={onClose}>
          Kapat
        </button>
      </div>
      {copied === 'ok' && <p className="us-note">Bağlantı kopyalandı.</p>}
      {copied === 'failed' && (
        <p className="us-note">Kopyalanamadı; bağlantıyı seçip kendiniz kopyalayın.</p>
      )}
      <p className="us-note">
        Bağlantı yalnız şimdi görünür; {formatExpiry(link.expiresAt)} tarihine kadar geçerlidir.
        Kaybolursa "Yeni bağlantı" ile yenisini üretin.
      </p>
    </PanelShell>
  );
}

function InvitationPanel({
  invitation,
  notice,
  onClose,
  onRenew,
  onRevoke,
}: {
  invitation: UserListItem;
  notice: string | undefined;
  onClose: () => void;
  onRenew: () => Promise<void>;
  onRevoke: () => Promise<void>;
}) {
  const [busy, setBusy] = useState(false);
  const run = (action: () => Promise<void>) => {
    setBusy(true);
    void action().finally(() => {
      setBusy(false);
    });
  };
  return (
    <PanelShell title={invitation.fullName} busy={busy} onClose={onClose}>
      {notice !== undefined && (
        <div className="cs-alert cs-alert-danger" role="alert">
          {notice}
        </div>
      )}
      <p className="us-note">
        {ROLE_LABELS[invitation.role]} · {STATUS_LABELS[invitation.status]}
        {invitation.expiresAt != null && invitation.status === 'pending'
          ? ` · ${formatExpiry(invitation.expiresAt)} tarihine kadar geçerli`
          : ''}
      </p>
      <div className="us-actions">
        <button
          className="sk-btn"
          type="button"
          disabled={busy}
          onClick={() => {
            run(onRenew);
          }}
        >
          Yeni bağlantı
        </button>
        <button
          className="sk-btn"
          type="button"
          disabled={busy}
          onClick={() => {
            run(onRevoke);
          }}
        >
          Daveti geri al
        </button>
      </div>
      <p className="us-note">Yeni bağlantı eskisini geçersiz kılar.</p>
    </PanelShell>
  );
}

function UserPanel({
  user,
  notice,
  onClose,
  onSaveRole,
  onDeactivate,
  onReactivate,
}: {
  user: UserListItem;
  notice: string | undefined;
  onClose: () => void;
  onSaveRole: (role: Role) => Promise<void>;
  onDeactivate: () => Promise<void>;
  onReactivate: () => Promise<void>;
}) {
  const [role, setRole] = useState<Role>(user.role);
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const run = (action: () => Promise<void>) => {
    setBusy(true);
    void action().finally(() => {
      setBusy(false);
    });
  };
  const alert = notice !== undefined && (
    <div className="cs-alert cs-alert-danger" role="alert">
      {notice}
    </div>
  );

  if (user.isSelf) {
    return (
      <PanelShell title={`${user.fullName} (siz)`} onClose={onClose}>
        <p className="us-note">Rol: {ROLE_LABELS[user.role]}</p>
        <p className="us-note">
          Kendi rolünüzü ya da erişiminizi değiştiremezsiniz; başka bir sahip değiştirebilir.
        </p>
      </PanelShell>
    );
  }

  if (user.status === 'inactive') {
    return (
      <PanelShell title={user.fullName} busy={busy} onClose={onClose}>
        {alert}
        <p className="us-note">Rol: {ROLE_LABELS[user.role]} · Erişim kapalı</p>
        <p className="us-note">Giriş yapamaz; kayıtları ve geçmişi korunur.</p>
        <div className="us-actions">
          <button
            className="sk-btn"
            type="button"
            disabled={busy}
            onClick={() => {
              run(onReactivate);
            }}
          >
            Erişimi aç
          </button>
        </div>
      </PanelShell>
    );
  }

  return (
    <PanelShell title={user.fullName} busy={busy} onClose={onClose}>
      {alert}
      {confirming ? (
        <div className="us-confirm" role="alertdialog" aria-label="Erişimi kapat">
          <p>
            <b>{user.fullName} artık giriş yapamaz.</b> Kayıtları ve geçmişi korunur.
          </p>
          <div className="us-actions">
            <button
              className="sk-btn gd-btn-danger"
              type="button"
              disabled={busy}
              onClick={() => {
                run(async () => {
                  await onDeactivate();
                  setConfirming(false);
                });
              }}
            >
              Erişimi kapat
            </button>
            <button
              className="sk-btn"
              type="button"
              onClick={() => {
                setConfirming(false);
              }}
            >
              Vazgeç
            </button>
          </div>
        </div>
      ) : (
        <form
          className="us-form"
          noValidate
          onSubmit={(event) => {
            event.preventDefault();
            run(() => onSaveRole(role));
          }}
        >
          <div className="fld">
            <label htmlFor="user-role">Rol</label>
            <select
              id="user-role"
              value={role}
              onChange={(event) => {
                setRole(event.target.value as Role);
              }}
            >
              {ROLES.map((r) => (
                <option key={r} value={r}>
                  {ROLE_LABELS[r]}
                </option>
              ))}
            </select>
          </div>
          <div className="us-actions">
            <button
              className="sk-btn sk-btn-primary"
              type="submit"
              disabled={busy || role === user.role}
            >
              Kaydet
            </button>
            <button
              className="sk-btn"
              type="button"
              disabled={busy}
              onClick={() => {
                setConfirming(true);
              }}
            >
              Erişimi kapat
            </button>
          </div>
        </form>
      )}
    </PanelShell>
  );
}
