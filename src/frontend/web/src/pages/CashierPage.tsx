import { useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { cashierApi } from '../api/client';

export function CashierPage() {
  const qc = useQueryClient();
  const [tab, setTab]           = useState<'deposit' | 'withdraw' | 'history'>('deposit');
  const [amount, setAmount]     = useState('');
  const [provider, setProvider] = useState('SimulatedWallet');
  const [token, setToken]       = useState('');
  const [dest, setDest]         = useState('');
  const [msg, setMsg]           = useState('');

  const { data: bal } = useQuery({
    queryKey: ['balance'],
    queryFn:  () => cashierApi.getBalance().then(r => r.data),
    refetchInterval: 10_000,
  });

  const { data: txns } = useQuery({
    queryKey: ['transactions'],
    queryFn:  () => cashierApi.getTransactions().then(r => r.data),
    enabled:  tab === 'history',
  });

  const deposit = useMutation({
    mutationFn: () => cashierApi.deposit({ amount: Math.round(parseFloat(amount) * 100), provider, paymentToken: token || 'simulated' }),
    onSuccess:  () => { setMsg('Deposit successful!'); qc.invalidateQueries({ queryKey: ['balance', 'transactions'] }); },
    onError:    (e: any) => setMsg(e.response?.data?.error ?? 'Deposit failed.'),
  });

  const withdraw = useMutation({
    mutationFn: () => cashierApi.withdraw({ amount: Math.round(parseFloat(amount) * 100), destination: dest }),
    onSuccess:  () => { setMsg('Withdrawal submitted (pending).'); qc.invalidateQueries({ queryKey: ['balance', 'transactions'] }); },
    onError:    (e: any) => setMsg(e.response?.data?.error ?? 'Withdrawal failed.'),
  });

  const chips = (bal?.chipBalance ?? 0) / 100;

  return (
    <div style={s.page}>
      <h1 style={s.title}>Cashier</h1>
      <div style={s.balanceCard}>
        <div style={s.balLabel}>Chip Balance</div>
        <div style={s.balValue}>${chips.toFixed(2)}</div>
      </div>

      <div style={s.tabs}>
        {(['deposit','withdraw','history'] as const).map(t => (
          <button key={t} style={{ ...s.tab, ...(tab === t ? s.tabActive : {}) }}
            onClick={() => { setTab(t); setMsg(''); }}>
            {t.charAt(0).toUpperCase() + t.slice(1)}
          </button>
        ))}
      </div>

      {msg && <div style={{ ...s.msg, background: msg.includes('failed') || msg.includes('Failed') ? '#c0392b' : '#27ae60' }}>{msg}</div>}

      {tab === 'deposit' && (
        <div style={s.form}>
          <label style={s.label}>Amount ($)</label>
          <input style={s.input} type="number" min="1" placeholder="e.g. 100" value={amount} onChange={e => setAmount(e.target.value)} />
          <label style={s.label}>Payment Method</label>
          <select style={s.select} value={provider} onChange={e => setProvider(e.target.value)}>
            <option value="SimulatedWallet">Simulated Wallet (instant)</option>
            <option value="SimulatedCard">Simulated Card (95% success)</option>
            <option value="SimulatedBank">Simulated Bank Transfer (2–5s)</option>
          </select>
          {provider === 'SimulatedCard' && (
            <>
              <label style={s.label}>Card Number</label>
              <input style={s.input} placeholder="4111111111111111" value={token} onChange={e => setToken(e.target.value)} />
            </>
          )}
          <button style={s.btn} onClick={() => deposit.mutate()} disabled={!amount || deposit.isPending}>
            {deposit.isPending ? 'Processing…' : `Deposit $${amount || '0'}`}
          </button>
        </div>
      )}

      {tab === 'withdraw' && (
        <div style={s.form}>
          <label style={s.label}>Amount ($)</label>
          <input style={s.input} type="number" min="1" placeholder="e.g. 50" value={amount} onChange={e => setAmount(e.target.value)} />
          <label style={s.label}>Destination</label>
          <input style={s.input} placeholder="Bank account / wallet reference" value={dest} onChange={e => setDest(e.target.value)} />
          <div style={s.note}>Withdrawals are processed within 1 business day (simulated T+1).</div>
          <button style={{ ...s.btn, background: '#2980b9' }} onClick={() => withdraw.mutate()} disabled={!amount || !dest || withdraw.isPending}>
            {withdraw.isPending ? 'Submitting…' : `Withdraw $${amount || '0'}`}
          </button>
        </div>
      )}

      {tab === 'history' && (
        <div style={s.historyTable}>
          <div style={s.hdrRow}>
            <span>Date</span><span>Type</span><span>Amount</span><span>Status</span><span>Provider</span>
          </div>
          {(txns?.items ?? []).map((t: any) => (
            <div key={t.id} style={s.txnRow}>
              <span style={{ color: '#aaa', fontSize: 12 }}>{new Date(t.createdAt).toLocaleDateString()}</span>
              <span>{t.type}</span>
              <span style={{ color: t.type === 'Deposit' ? '#27ae60' : '#e74c3c', fontWeight: 700 }}>
                {t.type === 'Deposit' ? '+' : '−'}${(t.amount / 100).toFixed(2)}
              </span>
              <span style={{ color: t.status === 'Completed' ? '#27ae60' : t.status === 'Pending' ? '#f1c40f' : '#e74c3c', fontSize: 12 }}>
                {t.status}
              </span>
              <span style={{ color: '#aaa', fontSize: 12 }}>{t.providerName ?? '—'}</span>
            </div>
          ))}
          {!txns?.items?.length && <div style={{ color: '#aaa', padding: 24, textAlign: 'center' }}>No transactions yet.</div>}
        </div>
      )}
    </div>
  );
}

const s = {
  page:        { background: '#0d2137', minHeight: '100vh', padding: 24, color: '#fff' } as const,
  title:       { color: '#f1c40f', fontSize: 26, fontWeight: 800, marginBottom: 20 } as const,
  balanceCard: { background: '#1a3a5c', borderRadius: 10, padding: '20px 28px', marginBottom: 24, display: 'inline-block' } as const,
  balLabel:    { color: '#7fb3d3', fontSize: 13 } as const,
  balValue:    { color: '#f1c40f', fontSize: 36, fontWeight: 800 } as const,
  tabs:        { display: 'flex', gap: 8, marginBottom: 20 } as const,
  tab:         { padding: '8px 20px', borderRadius: 6, border: '1px solid #2a5a8c', background: 'transparent', color: '#aaa', cursor: 'pointer', fontSize: 14 } as const,
  tabActive:   { background: '#1a3a5c', color: '#f1c40f', borderColor: '#f1c40f' } as const,
  msg:         { padding: '10px 16px', borderRadius: 6, marginBottom: 16, fontWeight: 600 } as const,
  form:        { background: '#0f2a40', borderRadius: 10, padding: 24, maxWidth: 420, display: 'flex', flexDirection: 'column' as const, gap: 10 },
  label:       { color: '#7fb3d3', fontSize: 13 } as const,
  input:       { background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, padding: '10px 12px', color: '#fff', fontSize: 15 } as const,
  select:      { background: '#0d2137', border: '1px solid #2a5a8c', borderRadius: 6, padding: '10px 12px', color: '#fff', fontSize: 15 } as const,
  note:        { color: '#7fb3d3', fontSize: 12 } as const,
  btn:         { padding: '12px 0', background: '#27ae60', border: 'none', borderRadius: 6, fontWeight: 700, fontSize: 15, cursor: 'pointer', color: '#fff', marginTop: 4 } as const,
  historyTable:{ background: '#0f2a40', borderRadius: 10, overflow: 'hidden' } as const,
  hdrRow:      { display: 'grid', gridTemplateColumns: '1fr 1fr 1fr 1fr 1fr', padding: '10px 16px', background: '#1a3a5c', color: '#7fb3d3', fontSize: 12 } as const,
  txnRow:      { display: 'grid', gridTemplateColumns: '1fr 1fr 1fr 1fr 1fr', padding: '12px 16px', borderBottom: '1px solid #0d2137', fontSize: 14 } as const,
};
