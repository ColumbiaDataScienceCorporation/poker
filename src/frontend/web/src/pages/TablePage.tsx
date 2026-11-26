import { useParams } from 'react-router-dom';
import { PokerTable } from '../components/table/PokerTable';

export function TablePage() {
  const { id } = useParams<{ id: string }>();
  if (!id) return <div style={{ color: '#fff' }}>Invalid table ID</div>;
  return <PokerTable tableId={id} />;
}
