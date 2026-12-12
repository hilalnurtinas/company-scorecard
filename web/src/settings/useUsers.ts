// Kullanıcı yönetimi istekleri — spec 0024 Req 2–7. Kurallar ve iletiler sunucuda; önyüz yalnız gösterir.
import {
  api,
  type InvitationLink,
  type ProblemDetails,
  type Role,
  type UserListItem,
} from '../api/client';

export const SAVE_ERROR_MESSAGE =
  'Değişiklik kaydedilemedi. Bağlantınızı kontrol edip tekrar deneyin.';

export type Outcome<T> =
  | { kind: 'ok'; value: T }
  /** 400: alan (fullName, email) → iletiler. */
  | { kind: 'invalid'; fields: Record<string, string[]> }
  /** 409/404/403: sunucunun iletisi. */
  | { kind: 'conflict'; code: string | undefined; message: string }
  | { kind: 'error' };

async function outcome<T>(
  request: Promise<{ data?: T; error?: unknown; response: Response }>,
): Promise<Outcome<T>> {
  try {
    const result = await request;
    const { data, response } = result;
    const error = result.error as ProblemDetails | undefined;
    if (response.status === 204) return { kind: 'ok', value: undefined as T };
    if (data !== undefined) return { kind: 'ok', value: data };
    if (response.status === 400 && error?.errors !== undefined) {
      const fields: Record<string, string[]> = {};
      for (const [key, messages] of Object.entries(error.errors)) {
        const name = key.charAt(0).toLowerCase() + key.slice(1);
        fields[name] = [...(fields[name] ?? []), ...messages];
      }
      return { kind: 'invalid', fields };
    }
    if ([403, 404, 409].includes(response.status)) {
      return { kind: 'conflict', code: error?.code, message: error?.title ?? SAVE_ERROR_MESSAGE };
    }
    return { kind: 'error' };
  } catch {
    return { kind: 'error' };
  }
}

export async function listUsers(): Promise<UserListItem[] | 'forbidden' | 'error'> {
  try {
    const { data, response } = await api.GET('/api/users');
    if (data !== undefined) return data.users;
    return response.status === 403 ? 'forbidden' : 'error';
  } catch {
    return 'error';
  }
}

export const inviteUser = (fullName: string, email: string, role: Role) =>
  outcome<InvitationLink>(api.POST('/api/user-invitations', { body: { fullName, email, role } }));

export const renewInvitation = (id: string, version: number) =>
  outcome<InvitationLink>(
    api.POST('/api/user-invitations/{id}/renew', {
      params: { path: { id } },
      body: { version },
    }),
  );

export const revokeInvitation = (id: string, version: number) =>
  outcome<undefined>(
    api.POST('/api/user-invitations/{id}/revoke', {
      params: { path: { id } },
      body: { version },
    }),
  );

export const changeRole = (id: string, role: Role, version: number) =>
  outcome<undefined>(
    api.PUT('/api/users/{id}/role', { params: { path: { id } }, body: { role, version } }),
  );

export const deactivateUser = (id: string, version: number) =>
  outcome<undefined>(
    api.POST('/api/users/{id}/deactivate', { params: { path: { id } }, body: { version } }),
  );

export const reactivateUser = (id: string, version: number) =>
  outcome<undefined>(
    api.POST('/api/users/{id}/reactivate', { params: { path: { id } }, body: { version } }),
  );

/** Davet bağlantısı: fragment (`#`) sunucuya gönderilmez, istek loglarına düşmez (plan R4). */
export function invitationUrl(token: string): string {
  return `${window.location.origin}/davet#${token}`;
}

/** Son geçerlilik günü, İstanbul saatiyle `GG.AA.YYYY`. */
export function formatExpiry(iso: string): string {
  return new Date(iso).toLocaleDateString('tr-TR', {
    timeZone: 'Europe/Istanbul',
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
  });
}
