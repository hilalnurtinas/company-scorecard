// Spec 0019 Req 5; AC-5 (ekle, yeniden adlandır, aynı ad, kullanılan silinemez), AC-11 (kategoriler
// panelinin beş durumu); mockup 0019 #kategoriler-*.
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { withOrganization } from '../test/customers';
import { json, mockFetch, problem } from '../test/fetch';
import { CATEGORY_LIST, MONTH_DEC } from '../test/expenses';
import { freezeClock, renderAt, signIn } from '../test/render';

function categoriesApi(onWrite: (request: Request) => Response) {
  const writes: string[] = [];
  mockFetch(
    withOrganization('owner', async (request) => {
      const url = new URL(request.url);
      if (request.method !== 'GET') {
        const text = await request.text();
        writes.push(`${request.method} ${url.pathname} ${text}`);
        return onWrite(request);
      }
      if (url.pathname === '/api/expenses') return json(200, MONTH_DEC);
      if (url.pathname === '/api/expense-categories') return json(200, CATEGORY_LIST);
      return problem(404, 'Bulunamadı');
    }),
  );
  return writes;
}

async function openCategories() {
  renderAt('/giderler/2026-12/kategoriler');
  const panel = await screen.findByRole('complementary', { name: 'Kategoriler' });
  await within(panel).findByText('Seyahat');
  return panel;
}

const TRAVEL_ID = 'c0000001-0000-4000-8000-000000000005';

describe('CategoriesPanel', () => {
  beforeEach(() => {
    freezeClock();
    signIn();
  });

  it('liste iken kategoriler kullanım sayılarıyla gösterilir', async () => {
    categoriesApi(() => json(200, {}));
    const panel = await openCategories();
    const items = within(within(panel).getByRole('list', { name: 'Kategoriler' })).getAllByRole(
      'listitem',
    );
    expect(items.map((item) => item.querySelector('.gd-cat-name')?.textContent)).toEqual([
      'Personel3 gider',
      'Taşeron / dış hizmet2 gider',
      'Ofis ve operasyon4 gider',
      'Pazarlama1 gider',
      'Seyahatgider yok',
    ]);
  });

  it('kategori eklenince iken istek gider; aynı ad sunucunun mesajıyla alan yanında görünür', async () => {
    let duplicate = false;
    const writes = categoriesApi(() =>
      duplicate
        ? json(409, {
            title: 'Bu adla bir kategori zaten var.',
            status: 409,
            code: 'expense_category.duplicate_name',
          })
        : json(201, {
            id: 'c0000001-0000-4000-8000-0000000000ee',
            name: 'Eğitim',
            expenseCount: 0,
            recurrenceCount: 0,
          }),
    );
    const panel = await openCategories();
    const user = userEvent.setup();
    await user.type(within(panel).getByLabelText('Yeni kategori'), 'Eğitim');
    await user.click(within(panel).getByRole('button', { name: 'Kategori ekle' }));
    await waitFor(() => {
      expect(writes).toEqual(['POST /api/expense-categories {"name":"Eğitim"}']);
    });
    await waitFor(() => {
      expect(within(panel).getByLabelText('Yeni kategori')).toHaveValue('');
    });

    duplicate = true;
    await user.type(within(panel).getByLabelText('Yeni kategori'), 'personel');
    await user.click(within(panel).getByRole('button', { name: 'Kategori ekle' }));
    const input = within(panel).getByLabelText('Yeni kategori');
    await waitFor(() => {
      expect(input).toHaveAccessibleDescription('Bu adla bir kategori zaten var.');
    });
    expect(input).toHaveAttribute('aria-invalid', 'true');
  });

  it('yeniden adlandırma iken satırda alan açılır ve istek gider', async () => {
    const writes = categoriesApi(() =>
      json(200, {
        id: TRAVEL_ID,
        name: 'Seyahat ve konaklama',
        expenseCount: 0,
        recurrenceCount: 0,
      }),
    );
    const panel = await openCategories();
    const user = userEvent.setup();
    await user.click(
      within(panel).getByRole('button', { name: 'Seyahat kategorisini yeniden adlandır' }),
    );
    const input = within(panel).getByLabelText('Kategori adı');
    await user.clear(input);
    await user.type(input, 'Seyahat ve konaklama');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => {
      expect(writes).toEqual([
        `PUT /api/expense-categories/${TRAVEL_ID} {"name":"Seyahat ve konaklama"}`,
      ]);
    });
  });

  it('gideri olan kategori silinmek istenince iken "Bu kategoride gider var; silinemez." gösterilir', async () => {
    categoriesApi(() =>
      json(409, {
        title: 'Bu kategoride gider var; silinemez.',
        status: 409,
        code: 'expense_category.in_use',
      }),
    );
    const panel = await openCategories();
    await userEvent
      .setup()
      .click(within(panel).getByRole('button', { name: 'Personel kategorisini sil' }));
    expect(await within(panel).findByRole('alert')).toHaveTextContent(
      'Bu kategoride gider var; silinemez.',
    );
  });
  it('yeniden adlandırmada aynı ad iken hata alanın yanında ve alana bağlıdır', async () => {
    categoriesApi(() =>
      json(409, {
        title: 'Bu adla bir kategori zaten var.',
        status: 409,
        code: 'expense_category.duplicate_name',
      }),
    );
    const panel = await openCategories();
    const user = userEvent.setup();
    await user.click(
      within(panel).getByRole('button', { name: 'Seyahat kategorisini yeniden adlandır' }),
    );
    const input = within(panel).getByLabelText('Kategori adı');
    await user.clear(input);
    await user.type(input, 'Personel');
    await user.click(within(panel).getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => {
      expect(input).toHaveAccessibleDescription('Bu adla bir kategori zaten var.');
    });
    expect(input).toHaveAttribute('aria-invalid', 'true');
  });
});
