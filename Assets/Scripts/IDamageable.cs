
public interface IDamageable
{
    public void TakeDamage(float damage);

    /// <summary>
    /// 이미 죽었는지. 플레이어 대시가 "처치" 보너스(게이지)를 줄 때 사용.
    /// 구현하지 않은 대상(보스 본체·탄환·파괴 오브젝트 등)은 항상 false → 처치 보너스 없음.
    /// </summary>
    public bool IsDead => false;
}
